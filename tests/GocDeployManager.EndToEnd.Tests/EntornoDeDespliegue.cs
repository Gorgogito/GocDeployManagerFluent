using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using GocDeployManager.Infrastructure.Build;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Infrastructure.Git;
using GocDeployManager.Infrastructure.SqlServer;
using GocDeployManager.Infrastructure.Tests;

namespace GocDeployManager.EndToEnd.Tests
{
    internal sealed class LoggerEnMemoria : IAppLogger
    {
        public List<string> Lineas { get; } = new List<string>();
        public void Info(string mensaje) { lock (Lineas) Lineas.Add("INFO " + mensaje); }
        public void Warn(string mensaje) { lock (Lineas) Lineas.Add("WARN " + mensaje); }
        public void Error(string mensaje, Exception excepcion = null) { lock (Lineas) Lineas.Add("ERROR " + mensaje); }
    }

    /// <summary>
    /// Todo cableado como en el Bootstrapper pero contra recursos reales: git.exe, MSBuild.exe de .NET Framework, una base
    /// LocalDB con el esquema del DBA, el sistema de archivos y un repositorio git local en lugar de Bitbucket.
    /// </summary>
    internal sealed class EntornoDeDespliegue : IDisposable
    {
        public const string RutaMsBuildExe = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe";

        private readonly BaseDeDatosSqlServerDePrueba _bd = new BaseDeDatosSqlServerDePrueba();
        private readonly CarpetaTemporalDePrueba _temp = new CarpetaTemporalDePrueba();

        public Sistema Sistema { get; } = new Sistema("SIT", "SIT");
        public Sistema SistemaIdi { get; } = new Sistema("IDI", "IDI");
        public Ambiente Ambiente { get; }
        public RepositorioGitDePrueba Repositorio { get; }
        public RepositorioGitDePrueba RepositorioIdi { get; }
        public string DestinoIdi { get; }
        public string Destino { get; }
        public string RutaClonado { get; }
        public string CadenaConexion => _bd.CadenaConexion;
        public LoggerEnMemoria Logger { get; } = new LoggerEnMemoria();

        public DeploymentOrchestrator Orquestador { get; }
        public RespaldoService Respaldos { get; }
        public IBloqueoDespliegue Bloqueo { get; }
        public IDeployHistoryRepository Historial { get; }
        public ZipRespaldoStore AlmacenRespaldos { get; }

        public EntornoDeDespliegue(string ramaGoc = "feature/GOC-00001", bool conSegundoSistema = false)
        {
            Repositorio = new RepositorioGitDePrueba(Path.Combine(_temp.Ruta, "bitbucket", "sit"), ramaGoc);
            Destino = Path.Combine(_temp.Ruta, "ambiente", "SIT");

            if (conSegundoSistema)
            {
                RepositorioIdi = new RepositorioGitDePrueba(Path.Combine(_temp.Ruta, "bitbucket", "idi"), ramaGoc);
                DestinoIdi = Path.Combine(_temp.Ruta, "ambiente", "IDI");
            }
            RutaClonado = Path.Combine(_temp.Ruta, "clonado");
            var temporales = Path.Combine(_temp.Ruta, "temp");
            Directory.CreateDirectory(temporales);

            // Repositorios reales sobre la base de prueba.
            var sistemas = new SqlServerSistemaRepository(_bd.CadenaConexion);
            var configuraciones = new List<ConfiguracionSistema>
            {
                new ConfiguracionSistema(Sistema, Repositorio.Ruta, RepositorioGitDePrueba.CarpetaPrecompilada,
                    new SecuenciaDeBuild(Sistema, new[] { new PasoDeBuild(1, RepositorioGitDePrueba.CarpetaProyecto) })),
            };
            var destinos = new List<AmbienteSistema> { new AmbienteSistema(Sistema, Destino) };
            if (conSegundoSistema)
            {
                configuraciones.Add(new ConfiguracionSistema(SistemaIdi, RepositorioIdi.Ruta, RepositorioGitDePrueba.CarpetaPrecompilada,
                    new SecuenciaDeBuild(SistemaIdi, new[] { new PasoDeBuild(1, RepositorioGitDePrueba.CarpetaProyecto) })));
                destinos.Add(new AmbienteSistema(SistemaIdi, DestinoIdi));
            }
            sistemas.Guardar(configuraciones);
            Ambiente = new Ambiente("Produccion", destinos);
            new SqlServerAmbienteRepository(_bd.CadenaConexion).Guardar(new[] { Ambiente });

            Historial = new SqlServerDeployHistoryRepository(_bd.CadenaConexion);
            var exclusiones = new SqlServerExclusionRulesRepository(_bd.CadenaConexion); // sembrada con web.config
            AlmacenRespaldos = new ZipRespaldoStore(Path.Combine(_temp.Ruta, "respaldos"));
            Bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion);
            var deployer = new FileDeployer();

            Orquestador = new DeploymentOrchestrator(
                new GitClient("git.exe", temporales, TimeSpan.FromMinutes(2)),
                new MsBuildRunner(RutaMsBuildExe, TimeSpan.FromMinutes(2)),
                deployer, sistemas, exclusiones, Historial, AlmacenRespaldos, Bloqueo,
                new VerificadorEntorno("git.exe", RutaMsBuildExe), Logger, respaldosAConservar: 5, espacioMinimoBytes: 1024 * 1024);

            Respaldos = new RespaldoService(AlmacenRespaldos, deployer, exclusiones, Historial, Bloqueo, Logger, temporales);
        }

        public static bool MsBuildDisponible() => File.Exists(RutaMsBuildExe);

        public SolicitudDespliegue Solicitud(string goc = "GOC-00001") => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Domain.Entities.Goc.Crear(goc).Value), Ambiente, new[] { Sistema },
            "ana", "ana.win", "PC-01", "usuario-bb", "clave-bb", RutaClonado);

        public SolicitudDespliegue SolicitudAmbosSistemas(string goc = "GOC-00001") => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Domain.Entities.Goc.Crear(goc).Value), Ambiente, new[] { Sistema, SistemaIdi },
            "ana", "ana.win", "PC-01", "usuario-bb", "clave-bb", RutaClonado);

        public string LeerDestinoIdi(string relativa) => File.ReadAllText(Path.Combine(DestinoIdi, relativa));

        public IReadOnlyList<Despliegue> HistorialCompleto() => Historial.Buscar(new FiltroHistorial()).OrderBy(d => d.FechaHora).ToList();

        public int DespliegueEnCursoRegistros()
        {
            using (var c = new Microsoft.Data.SqlClient.SqlConnection(_bd.CadenaConexion))
            using (var cmd = c.CreateCommand())
            {
                c.Open();
                cmd.CommandText = "SELECT COUNT(*) FROM DespliegueEnCurso";
                return (int)cmd.ExecuteScalar();
            }
        }

        public string LeerDestino(string relativa) => File.ReadAllText(Path.Combine(Destino, relativa));
        public bool ExisteEnDestino(string relativa) => File.Exists(Path.Combine(Destino, relativa));
        public void EscribirDestino(string relativa, string contenido) => File.WriteAllText(Path.Combine(Destino, relativa), contenido);

        public void Dispose()
        {
            _bd.Dispose();
            // Los objetos de .git son de solo lectura: sin quitar el atributo, Directory.Delete falla en Windows.
            foreach (var archivo in new DirectoryInfo(_temp.Ruta).EnumerateFiles("*", SearchOption.AllDirectories))
                archivo.Attributes = FileAttributes.Normal;
            _temp.Dispose();
        }
    }
}
