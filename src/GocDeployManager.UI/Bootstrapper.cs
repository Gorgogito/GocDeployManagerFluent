using System;
using System.IO;
using GocDeployManager.Application.Ambientes;
using GocDeployManager.Application.Auth;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Application.Historial;
using GocDeployManager.Application.Ramas;
using GocDeployManager.Application.Sistemas;
using GocDeployManager.Application.Usuarios;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Infrastructure.Build;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Infrastructure.Git;
using GocDeployManager.Infrastructure.Json;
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
        public DeploymentOrchestrator Orquestador { get; }
        public IAppLogger Logger { get; }

        public string RutaClonado { get; }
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
            Directory.CreateDirectory(RutaLogs);
            Directory.CreateDirectory(RutaConfiguracion);

            var appUserRepo = new SqlServerAppUserRepository(cadena);
            var historialRepo = new SqlServerDeployHistoryRepository(cadena);
            var ambienteRepo = new SqlServerAmbienteRepository(cadena);
            var sistemaRepo = new SqlServerSistemaRepository(cadena);
            var ramaRepo = new SqlServerRamaRepository(cadena);
            var exclusionRepo = new JsonExclusionRulesRepository(Path.Combine(RutaConfiguracion, "ExclusionRules.json"));

            var hasher = new Pbkdf2PasswordHasher();
            var protector = new DpapiCredentialProtector();
            var git = new GitClient(rutaGitExe, RutaTemporales);
            var msbuild = new MsBuildRunner(rutaMsBuildExe);
            var deployer = new FileDeployer();
            Logger = new NLogAppLogger(RutaLogs);

            Autenticacion = new AuthenticationService(appUserRepo, hasher, protector, Logger);
            Usuarios = new UserManagementService(appUserRepo, hasher, protector, Logger);
            Ambientes = new AmbienteManagementService(ambienteRepo);
            Sistemas = new SistemaManagementService(sistemaRepo);
            Historial = new HistorialQueryService(historialRepo);
            Ramas = new RamaManagementService(ramaRepo);
            Orquestador = new DeploymentOrchestrator(git, msbuild, deployer, sistemaRepo, exclusionRepo, historialRepo, Logger);
        }

        private static string ResolverRuta(string rutaBase, string valor, string porDefecto)
        {
            valor = string.IsNullOrWhiteSpace(valor) ? porDefecto : valor;
            return Path.IsPathRooted(valor) ? valor : Path.GetFullPath(Path.Combine(rutaBase, valor));
        }
    }
}
