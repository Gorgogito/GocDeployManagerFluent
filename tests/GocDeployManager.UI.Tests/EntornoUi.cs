using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using GocDeployManager.Application.Auth;
using GocDeployManager.Domain.Entities;
using GocDeployManager.EndToEnd.Tests;
using GocDeployManager.Infrastructure.SqlServer;
using GocDeployManager.Infrastructure.Tests;
using Microsoft.Extensions.Configuration;

namespace GocDeployManager.UI.Tests
{
    /// <summary>
    /// La aplicación real (Bootstrapper completo) sobre una base LocalDB con el esquema del DBA y carpetas temporales, con
    /// datos de ejemplo: dos ambientes (Producción, crítico, y SIT), dos sistemas, un administrador y algo de historial.
    /// </summary>
    internal sealed class EntornoUi : IDisposable
    {
        public const string RutaMsBuildExe = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe";

        private readonly BaseDeDatosSqlServerDePrueba _bd = new BaseDeDatosSqlServerDePrueba();
        private readonly CarpetaTemporalDePrueba _temp = new CarpetaTemporalDePrueba();

        public Bootstrapper Bootstrapper { get; }
        public SesionUsuario Sesion { get; }
        public RepositorioGitDePrueba ProyectoSit { get; }
        public RepositorioGitDePrueba ProyectoIdi { get; }
        public string DestinoSit { get; }
        public string DestinoProduccionSit { get; }
        public string RutaRespaldos { get; }

        public EntornoUi(IDictionary<string, string> adicional = null)
        {
            var raiz = _temp.Ruta;
            RutaRespaldos = Path.Combine(raiz, "respaldos");
            var datos = new Dictionary<string, string>
            {
                ["CadenaConexionSqlServer"] = _bd.CadenaConexion,
                ["Rutas:Clonado"] = Path.Combine(raiz, "clonado"),
                ["Rutas:Temporales"] = Path.Combine(raiz, "temp"),
                ["Rutas:Logs"] = Path.Combine(raiz, "logs"),
                ["Rutas:Configuracion"] = Path.Combine(raiz, "config"),
                ["Rutas:Respaldos"] = RutaRespaldos,
                ["Validacion:EspacioMinimoMB"] = "1",
                ["Tiempos:GitMinutos"] = "2",
                ["Tiempos:MsBuildMinutos"] = "2",
                ["RutaMsBuildExe"] = RutaMsBuildExe,
                ["RutaGitExe"] = "git.exe",
            };
            if (adicional != null) foreach (var par in adicional) datos[par.Key] = par.Value;
            var config = new ConfigurationBuilder().AddInMemoryCollection(datos).Build();
            Bootstrapper = new Bootstrapper(config, raiz);

            var sit = new Sistema("SIT", "SIT");
            var idi = new Sistema("IDI", "IDI");
            ProyectoSit = new RepositorioGitDePrueba(Path.Combine(raiz, "proyectos", "sit"), "main");
            ProyectoIdi = new RepositorioGitDePrueba(Path.Combine(raiz, "proyectos", "idi"), "main");
            foreach (var p in new[] { ProyectoSit, ProyectoIdi })
            {
                p.EscribirProyecto(queCompile: true);
                p.EscribirWeb("index.html", "version 1");
            }

            DestinoSit = Path.Combine(raiz, "ambientes", "sit", "SIT");
            DestinoProduccionSit = Path.Combine(raiz, "ambientes", "prod", "SIT");
            var destinoProdIdi = Path.Combine(raiz, "ambientes", "prod", "IDI");
            var destinoSitIdi = Path.Combine(raiz, "ambientes", "sit", "IDI");

            new SqlServerSistemaRepository(_bd.CadenaConexion).Guardar(new[]
            {
                new ConfiguracionSistema(sit, ProyectoSit.Ruta, RepositorioGitDePrueba.CarpetaPrecompilada,
                    new SecuenciaDeBuild(sit, new[] { new PasoDeBuild(1, RepositorioGitDePrueba.CarpetaProyecto) })),
                new ConfiguracionSistema(idi, ProyectoIdi.Ruta, RepositorioGitDePrueba.CarpetaPrecompilada,
                    new SecuenciaDeBuild(idi, new[] { new PasoDeBuild(1, RepositorioGitDePrueba.CarpetaProyecto) })),
            });
            new SqlServerAmbienteRepository(_bd.CadenaConexion).Guardar(new[]
            {
                new Ambiente("Producción", new[] { new AmbienteSistema(sit, DestinoProduccionSit), new AmbienteSistema(idi, destinoProdIdi) }),
                new Ambiente("SIT", new[] { new AmbienteSistema(sit, DestinoSit), new AmbienteSistema(idi, destinoSitIdi) }),
            });

            var crear = Bootstrapper.Usuarios.CrearUsuario("admin", "Administrador de prueba", RolUsuario.Administrador, "Admin#12345");
            if (crear.IsFailure) throw new InvalidOperationException("No se pudo crear el usuario de prueba: " + crear.Error);
            Bootstrapper.Usuarios.EstablecerCredencialesBitbucket("admin", "admin-bb", "clave-bb");
            var usuario = Bootstrapper.Usuarios.ObtenerTodos().First(u => u.NombreUsuario == "admin");
            Sesion = new SesionUsuario(usuario, "clave-bb");

            // Historial: SIT en Producción se desplegó hace 2 días; el último intento de IDI falló.
            var historial = new SqlServerDeployHistoryRepository(_bd.CadenaConexion);
            historial.Registrar(Despliegue.RegistrarExitoso("ana", "ana.win", "PC-01", "GOC-00099", "feature/GOC-00099", "Producción",
                new[] { "SIT" }, TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(8), "Respaldos previos: SIT = 20261228-101500-000", DateTime.Now.AddDays(-2)));
            historial.Registrar(Despliegue.RegistrarExitoso("luis", "luis.win", "PC-02", "GOC-00100", "feature/GOC-00100", "Producción",
                new[] { "IDI" }, TimeSpan.FromSeconds(55), TimeSpan.FromSeconds(9), null, DateTime.Now.AddDays(-4)));
            historial.Registrar(Despliegue.RegistrarFallido("luis", "luis.win", "PC-02", "GOC-00101", "feature/GOC-00101", "Producción",
                new[] { "IDI" }, TimeSpan.FromSeconds(12), TimeSpan.Zero, "[IDI] Build (Proyecto): error CS1002: se esperaba ;", null, DateTime.Now.AddDays(-1)));
        }

        public static bool HerramientasDisponibles() => RepositorioGitDePrueba.GitDisponible() && File.Exists(RutaMsBuildExe);

        public string ConsultarDestino(string relativa) => File.ReadAllText(Path.Combine(DestinoSit, relativa));

        public void Dispose()
        {
            _temp.Dispose();
            _bd.Dispose();
        }
    }

    /// <summary>Búsqueda en el árbol visual.</summary>
    internal static class ArbolVisual
    {
        public static IEnumerable<T> Todos<T>(DependencyObject raiz) where T : DependencyObject
        {
            if (raiz == null) yield break;
            var cantidad = VisualTreeHelper.GetChildrenCount(raiz);
            for (var i = 0; i < cantidad; i++)
            {
                var hijo = VisualTreeHelper.GetChild(raiz, i);
                if (hijo is T t) yield return t;
                foreach (var nieto in Todos<T>(hijo)) yield return nieto;
            }
        }

        public static T Primero<T>(DependencyObject raiz, Func<T, bool> condicion = null) where T : DependencyObject =>
            Todos<T>(raiz).FirstOrDefault(x => condicion == null || condicion(x));
    }
}
