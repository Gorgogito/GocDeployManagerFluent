using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GocDeployManager.Application.Ambientes;
using GocDeployManager.Application.Auth;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Application.Exclusiones;
using GocDeployManager.Application.Historial;
using GocDeployManager.Application.Notificaciones;
using GocDeployManager.Application.Ramas;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Application.Sistemas;
using GocDeployManager.Application.Usuarios;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Infrastructure.Build;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Infrastructure.Git;
using GocDeployManager.Infrastructure.Notificaciones;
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

        // ── Actualización automática (apagada si no hay Actualizacion:Origen) ──
        /// <summary>null si no se configuró un origen de actualizaciones.</summary>
        public GocDeployManager.Infrastructure.Actualizacion.ActualizadorDeAplicacion Actualizador { get; }
        public bool BuscarActualizacionAlIniciar { get; }
        public static System.Version VersionActual { get; } = LeerVersionActual();

        private static System.Version LeerVersionActual()
        {
            var v = typeof(Bootstrapper).Assembly.GetName().Version;
            return new System.Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }

        // ── Avisos por correo / Teams (apagados por defecto) ──
        private NotificadorEnSegundoPlano _notificadorEnSegundoPlano;

        /// <summary>Envía por todos los canales habilitados sin consultar la política: para el mensaje de prueba.</summary>
        public NotificadorCompuesto NotificadorDePrueba { get; private set; }

        /// <summary>Resumen legible de cada canal para la pantalla de Configuración (sin secretos).</summary>
        public string EstadoCorreo { get; private set; }
        public string EstadoTeams { get; private set; }
        public string EstadoPolitica { get; private set; }

        /// <summary>Da un margen a los avisos en curso al cerrar la aplicación.</summary>
        public void EsperarAvisos(TimeSpan maximo) => _notificadorEnSegundoPlano?.Esperar(maximo);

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
            : this(CargarConfiguracion(AppContext.BaseDirectory), AppContext.BaseDirectory)
        {
        }

        private static IConfiguration CargarConfiguracion(string rutaBase) =>
            new ConfigurationBuilder()
                .SetBasePath(rutaBase)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile("appsettings.local.json", optional: true)
                .Build();

        /// <summary>Arma la aplicación con una configuración dada (las pruebas de la interfaz usan una base y carpetas de prueba).</summary>
        public Bootstrapper(IConfiguration config, string rutaBase)
        {

            RutaClonado = ResolverRuta(rutaBase, config["Rutas:Clonado"], @".\Data\Clonado");
            RutaTemporales = ResolverRuta(rutaBase, config["Rutas:Temporales"], @".\Data\Temp");
            RutaRespaldos = ResolverRuta(rutaBase, config["Rutas:Respaldos"], @".\Data\Respaldos");
            RespaldosAConservar = int.TryParse(config["Respaldos:Conservar"], out var conservar) && conservar >= 1 ? conservar : 5;
            EspacioMinimoBytes = (int.TryParse(config["Validacion:EspacioMinimoMB"], out var minimoMb) && minimoMb >= 0 ? minimoMb : 500) * 1024L * 1024L;
            RevertirSiFalla = !bool.TryParse(config["Despliegue:RevertirSiFalla"], out var revertir) || revertir;
            CopiaDiferencial = !bool.TryParse(config["Despliegue:CopiaDiferencial"], out var diferencial) || diferencial;
            AvisarAlTerminar = !bool.TryParse(config["Notificaciones:AlTerminar"], out var avisar) || avisar;
            SonidoAlTerminar = !bool.TryParse(config["Notificaciones:Sonido"], out var sonido) || sonido;
            var origenActualizaciones = config["Actualizacion:Origen"];
            if (!string.IsNullOrWhiteSpace(origenActualizaciones))
                Actualizador = new GocDeployManager.Infrastructure.Actualizacion.ActualizadorDeAplicacion(origenActualizaciones, VersionActual);
            BuscarActualizacionAlIniciar = !bool.TryParse(config["Actualizacion:BuscarAlIniciar"], out var buscarAlIniciar) || buscarAlIniciar;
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

            // Los avisos son opcionales: cada canal solo se activa si está habilitado y bien configurado.
            var canales = new List<INotificadorDespliegue>();
            var correo = new OpcionesCorreo
            {
                Servidor = config["Notificaciones:Correo:Servidor"],
                Puerto = int.TryParse(config["Notificaciones:Correo:Puerto"], out var puertoSmtp) ? puertoSmtp : 587,
                UsarSsl = !bool.TryParse(config["Notificaciones:Correo:UsarSsl"], out var ssl) || ssl,
                Usuario = config["Notificaciones:Correo:Usuario"],
                Contrasena = config["Notificaciones:Correo:Contrasena"],
                De = config["Notificaciones:Correo:De"],
                Para = config.GetSection("Notificaciones:Correo:Para").GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToList(),
            };
            if (!(bool.TryParse(config["Notificaciones:Correo:Habilitado"], out var correoOn) && correoOn))
                EstadoCorreo = "Desactivado";
            else if (correo.Validar() is string problemaCorreo)
                EstadoCorreo = "Habilitado pero incompleto: " + problemaCorreo;
            else
            {
                canales.Add(new NotificadorCorreo(correo));
                EstadoCorreo = $"Activo: {correo.Servidor}:{correo.Puerto} → {string.Join(", ", correo.Para)}";
            }

            var urlTeams = config["Notificaciones:Teams:WebhookUrl"];
            if (!(bool.TryParse(config["Notificaciones:Teams:Habilitado"], out var teamsOn) && teamsOn))
                EstadoTeams = "Desactivado";
            else if (NotificadorTeams.ValidarUrl(urlTeams) is string problemaTeams)
                EstadoTeams = "Habilitado pero incompleto: " + problemaTeams;
            else
            {
                canales.Add(new NotificadorTeams(urlTeams));
                EstadoTeams = "Activo (webhook configurado)";
            }

            var soloFallos = string.Equals(config["Notificaciones:Cuando"], "SoloFallos", StringComparison.OrdinalIgnoreCase);
            var ambientesAviso = config.GetSection("Notificaciones:Ambientes").GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            EstadoPolitica = (soloFallos ? "Solo despliegues fallidos" : "Todos los despliegues") +
                             (ambientesAviso.Count > 0 ? " · ambientes: " + string.Join(", ", ambientesAviso) : " · todos los ambientes");

            var compuesto = new NotificadorCompuesto(canales, new PoliticaDeNotificacion(soloFallos, ambientesAviso), Logger);
            NotificadorDePrueba = compuesto;
            _notificadorEnSegundoPlano = canales.Count > 0 ? new NotificadorEnSegundoPlano(compuesto, Logger) : null;
            Autenticacion = new AuthenticationService(appUserRepo, hasher, protector, Logger);
            Usuarios = new UserManagementService(appUserRepo, hasher, protector, Logger);
            Ambientes = new AmbienteManagementService(ambienteRepo);
            Sistemas = new SistemaManagementService(sistemaRepo);
            Historial = new HistorialQueryService(historialRepo);
            Ramas = new RamaManagementService(ramaRepo);
            Orquestador = new DeploymentOrchestrator(git, msbuild, deployer, sistemaRepo, exclusionRepo, historialRepo, respaldoStore, bloqueo, verificador, Logger, RespaldosAConservar, EspacioMinimoBytes, RevertirSiFalla, RutaTemporales, _notificadorEnSegundoPlano);
            Respaldos = new RespaldoService(respaldoStore, deployer, exclusionRepo, historialRepo, bloqueo, Logger, RutaTemporales, _notificadorEnSegundoPlano);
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
