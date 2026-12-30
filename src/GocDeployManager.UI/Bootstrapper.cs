using System;
using System.IO;
using System.Linq;
using GocDeployManager.Application.Ambientes;
using GocDeployManager.Application.Auth;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Application.Exclusiones;
using GocDeployManager.Application.Historial;
using GocDeployManager.Application.Ramas;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Application.Sistemas;
using GocDeployManager.Application.Usuarios;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Infrastructure.Build;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Infrastructure.Git;
using GocDeployManager.Infrastructure.SqlServer;
using GocDeployManager.Services;
using Microsoft.Extensions.Configuration;

namespace GocDeployManager.UI
{
    /// <summary>
    /// Composition root: única clase que conoce Infrastructure y Services a la vez
    /// que Application. La configuración se lee de appsettings.json y, opcionalmente,
    /// de appsettings.local.json (no se versiona; sirve para sobrescribir la conexión).
    /// </summary>
    public sealed class Bootstrapper
    {
        public AuthenticationService Autenticacion { get; }
        public UserManagementService Usuarios { get; }
        public AmbienteManagementService Ambientes { get; }
        public SistemaManagementService Sistemas { get; }
        public HistorialQueryService Historial { get; }
        public RamaManagementService Ramas { get; }
        public RespaldoService Respaldos { get; }
        public ReglasExclusionService Exclusiones { get; }
        public AmbientesCriticos AmbientesCriticos { get; }
        public DeploymentOrchestrator Orquestador { get; }
        public IAppLogger Logger { get; }

        public string RutaClonado { get; }
        public string RutaRespaldos { get; }
        public int RespaldosAConservar { get; }
        public long EspacioMinimoBytes { get; }

        /// <summary>Si una copia falla, devolver automáticamente los sistemas ya copiados a su estado anterior.</summary>
        public bool RevertirSiFalla { get; }

        /// <summary>No reescribir en el destino los archivos que ya están idénticos (Despliegue:CopiaDiferencial).</summary>
        public bool CopiaDiferencial { get; }

        /// <summary>Avisar (barra de tareas y sonido) cuando el despliegue termina y la ventana no está al frente.</summary>
        public bool AvisarAlTerminar { get; }
        public bool SonidoAlTerminar { get; }

        /// <summary>Tiempo máximo de cada comando git / paso de MSBuild; null = sin límite.</summary>
        public TimeSpan? TiempoMaximoGit { get; }
        public TimeSpan? TiempoMaximoMsBuild { get; }
        public string RutaTemporales { get; }
        public string RutaLogs { get; }
        public string RutaConfiguracion { get; }
        public string RutaMsBuildExe { get; }
        public string RutaGitExe { get; }

        /// <summary>Cadena de conexión sin la contraseña, apta para mostrar en pantalla.</summary>
        public string CadenaConexionEnmascarada { get; }

        public Bootstrapper()
        {
            var rutaBase = AppContext.BaseDirectory;
            var config = new ConfigurationBuilder()
                .SetBasePath(rutaBase)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile("appsettings.local.json", optional: true)
                .Build();

            RutaClonado = ResolverRuta(rutaBase, config["Rutas:Clonado"], @".\Data\Clonado");
            RutaTemporales = ResolverRuta(rutaBase, config["Rutas:Temporales"], @".\Data\Temp");
            RutaRespaldos = ResolverRuta(rutaBase, config["Rutas:Respaldos"], @".\Data\Respaldos");
            RespaldosAConservar = int.TryParse(config["Respaldos:Conservar"], out var conservar) && conservar >= 1 ? conservar : 5;
            EspacioMinimoBytes = (int.TryParse(config["Validacion:EspacioMinimoMB"], out var minimoMb) && minimoMb >= 0 ? minimoMb : 500) * 1024L * 1024L;
            RevertirSiFalla = !bool.TryParse(config["Despliegue:RevertirSiFalla"], out var revertir) || revertir;
            CopiaDiferencial = !bool.TryParse(config["Despliegue:CopiaDiferencial"], out var diferencial) || diferencial;
            AvisarAlTerminar = !bool.TryParse(config["Notificaciones:AlTerminar"], out var avisar) || avisar;
            SonidoAlTerminar = !bool.TryParse(config["Notificaciones:Sonido"], out var sonido) || sonido;
            TiempoMaximoGit = LeerMinutos(config["Tiempos:GitMinutos"], 10);
            TiempoMaximoMsBuild = LeerMinutos(config["Tiempos:MsBuildMinutos"], 30);
            var criticos = config.GetSection("AmbientesCriticos").GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            AmbientesCriticos = new AmbientesCriticos(criticos.Count > 0 ? criticos : AmbientesCriticos.PorDefecto.ToList());
            RutaLogs = ResolverRuta(rutaBase, config["Rutas:Logs"], @".\Data\Logs");
            RutaConfiguracion = ResolverRuta(rutaBase, config["Rutas:Configuracion"], @".\Data\Config");

            var cadena = config["CadenaConexionSqlServer"]
                ?? throw new InvalidOperationException("Falta 'CadenaConexionSqlServer' en appsettings.json.");
            var rutaMsBuildExe = config["RutaMsBuildExe"] ?? @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe";
            var rutaGitExe = config["RutaGitExe"] ?? "git.exe";
            RutaMsBuildExe = rutaMsBuildExe;
            RutaGitExe = rutaGitExe;
            CadenaConexionEnmascarada = System.Text.RegularExpressions.Regex.Replace(
                cadena, @"(Password|Pwd)\s*=\s*[^;]*", "$1=********", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            Directory.CreateDirectory(RutaClonado);
            Directory.CreateDirectory(RutaTemporales);
            Directory.CreateDirectory(RutaRespaldos);
            Directory.CreateDirectory(RutaLogs);
            Directory.CreateDirectory(RutaConfiguracion);

            var appUserRepo = new SqlServerAppUserRepository(cadena);
            var historialRepo = new SqlServerDeployHistoryRepository(cadena);
            var ambienteRepo = new SqlServerAmbienteRepository(cadena);
            var sistemaRepo = new SqlServerSistemaRepository(cadena);
            var ramaRepo = new SqlServerRamaRepository(cadena);
            // ExclusionRules.json (por equipo) es el formato anterior: solo siembra la tabla compartida la primera vez.
            var exclusionRepo = new SqlServerExclusionRulesRepository(cadena, Path.Combine(RutaConfiguracion, "ExclusionRules.json"));

            var hasher = new Pbkdf2PasswordHasher();
            var protector = new DpapiCredentialProtector();
            var git = new GitClient(rutaGitExe, RutaTemporales, TiempoMaximoGit);
            var msbuild = new MsBuildRunner(rutaMsBuildExe, TiempoMaximoMsBuild);
            var deployer = new FileDeployer(CopiaDiferencial);
            var respaldoStore = new ZipRespaldoStore(RutaRespaldos);
            var bloqueo = new SqlServerBloqueoDespliegue(cadena);
            var verificador = new VerificadorEntorno(rutaGitExe, rutaMsBuildExe);
            Logger = new NLogAppLogger(RutaLogs);

            Autenticacion = new AuthenticationService(appUserRepo, hasher, protector, Logger);
            Usuarios = new UserManagementService(appUserRepo, hasher, protector, Logger);
            Ambientes = new AmbienteManagementService(ambienteRepo);
            Sistemas = new SistemaManagementService(sistemaRepo);
            Historial = new HistorialQueryService(historialRepo);
            Ramas = new RamaManagementService(ramaRepo);
            Orquestador = new DeploymentOrchestrator(git, msbuild, deployer, sistemaRepo, exclusionRepo, historialRepo, respaldoStore, bloqueo, verificador, Logger, RespaldosAConservar, EspacioMinimoBytes, RevertirSiFalla, RutaTemporales);
            Respaldos = new RespaldoService(respaldoStore, deployer, exclusionRepo, historialRepo, bloqueo, Logger, RutaTemporales);
            Exclusiones = new ReglasExclusionService(exclusionRepo, Logger);
        }

        // Minutos en la configuración; 0 o negativo = sin límite; vacío o inválido = el valor por defecto.
        private static TimeSpan? LeerMinutos(string valor, int porDefecto)
        {
            if (!int.TryParse(valor, out var minutos)) minutos = porDefecto;
            return minutos > 0 ? TimeSpan.FromMinutes(minutos) : (TimeSpan?)null;
        }

        private static string ResolverRuta(string rutaBase, string valor, string porDefecto)
        {
            valor = string.IsNullOrWhiteSpace(valor) ? porDefecto : valor;
            return Path.IsPathRooted(valor) ? valor : Path.GetFullPath(Path.Combine(rutaBase, valor));
        }
    }
}
