using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using GocDeployManager.UI.Actualizacion;
using GocDeployManager.UI.Shell;
using NUnit.Framework;

namespace GocDeployManager.UI.Tests
{
    [TestFixture]
    public class ActualizacionUiTests
    {
        private string _origen;

        [SetUp]
        public void SetUp()
        {
            if (!EntornoUi.HerramientasDisponibles()) Assert.Ignore("Se necesita git y MSBuild.");
            _origen = Path.Combine(Path.GetTempPath(), "gocupd-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_origen);
            HiloUi.Bindings.Limpiar();
        }

        [TearDown]
        public void TearDown() { try { Directory.Delete(_origen, true); } catch { } }

        private void Manifiesto(string version, string notas = "Mejoras de prueba") =>
            File.WriteAllText(Path.Combine(_origen, "actualizacion.json"),
                "{\"Version\":\"" + version + "\",\"Archivo\":\"GocDeployManager-" + version + ".zip\",\"Sha256\":\"" + new string('a', 64) + "\",\"Notas\":\"" + notas + "\"}");

        /// <summary>Ya estamos en el hilo de la interfaz: se espera la búsqueda bombeando mensajes (bloquear aquí la dejaría sin continuar).</summary>
        private static void BuscarManual(ShellWindow shell)
        {
            var tarea = shell.BuscarActualizacionAsync(true);
            Assert.That(HiloUi.EsperarHasta(() => tarea.IsCompleted, 10000), Is.True, "la búsqueda terminó");
        }

        private void ConShell(IDictionary<string, string> config, Action<ShellWindow, Wpf.Ui.Controls.InfoBar> prueba)
        {
            using (var e = new EntornoUi(config))
                HiloUi.Ejecutar(() =>
                {
                    var shell = new ShellWindow(e.Bootstrapper, e.Sesion)
                    {
                        Width = 1280, Height = 800, Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                    };
                    shell.Show();
                    try { prueba(shell, (Wpf.Ui.Controls.InfoBar)shell.FindName("barraActualizacion")); }
                    finally { shell.Close(); }
                });
        }

        [Test]
        public void ConUnaVersionNueva_ElShellLaAnunciaAlAbrir()
        {
            Manifiesto("99.0.0");
            ConShell(new Dictionary<string, string> { ["Actualizacion:Origen"] = _origen }, (shell, barra) =>
            {
                Assert.That(HiloUi.EsperarHasta(() => barra.IsOpen), Is.True, "la barra aparece sola");
                Assert.That(barra.Title, Does.Contain("99.0.0"));
                Assert.That(barra.Message, Is.Not.Null);
                HiloUi.Capturar(shell, "actualizacion-disponible");
            });
        }

        [Test]
        public void SiLaVersionPublicadaNoEsNueva_NoSeMuestraNada()
        {
            Manifiesto("0.0.1");
            ConShell(new Dictionary<string, string> { ["Actualizacion:Origen"] = _origen }, (shell, barra) =>
            {
                HiloUi.EsperarHasta(() => barra.IsOpen, 1500);
                Assert.That(barra.IsOpen, Is.False);
            });
        }

        [Test]
        public void SinOrigenConfigurado_NoHayBarraNiBusqueda()
        {
            ConShell(null, (shell, barra) =>
            {
                HiloUi.EsperarHasta(() => barra.IsOpen, 1000);
                Assert.That(barra.IsOpen, Is.False);
            });
        }

        [Test]
        public void SiElOrigenNoResponde_LaAplicacionSigueNormalYNoMuestraErrores()
        {
            ConShell(new Dictionary<string, string> { ["Actualizacion:Origen"] = Path.Combine(_origen, "no-existe") }, (shell, barra) =>
            {
                HiloUi.EsperarHasta(() => barra.IsOpen, 1500);
                Assert.That(barra.IsOpen, Is.False, "una búsqueda automática que falla no molesta al operador");
            });
        }

        [Test]
        public void BuscarAlIniciarApagado_NoConsultaHastaQueSePida()
        {
            Manifiesto("99.0.0");
            ConShell(new Dictionary<string, string> { ["Actualizacion:Origen"] = _origen, ["Actualizacion:BuscarAlIniciar"] = "false" }, (shell, barra) =>
            {
                HiloUi.EsperarHasta(() => barra.IsOpen, 1500);
                Assert.That(barra.IsOpen, Is.False);

                BuscarManual(shell);
                Assert.That(barra.IsOpen, Is.True);
                Assert.That(barra.Title, Does.Contain("99.0.0"));
            });
        }

        [Test]
        public void LaBusquedaManual_DiceCuandoEstasAlDia_YCuandoNoPuedeConsultar()
        {
            Manifiesto("0.0.1");
            ConShell(new Dictionary<string, string> { ["Actualizacion:Origen"] = _origen, ["Actualizacion:BuscarAlIniciar"] = "false" }, (shell, barra) =>
            {
                BuscarManual(shell);
                Assert.That(barra.IsOpen, Is.True);
                Assert.That(barra.Title, Is.EqualTo("Estás al día"));

                File.Delete(Path.Combine(_origen, "actualizacion.json"));
                BuscarManual(shell);
                Assert.That(barra.Title, Is.EqualTo("No se pudo buscar actualizaciones"));
                Assert.That(barra.Message, Does.Contain("actualizacion.json"));
            });
        }

        [Test]
        public void LosArgumentosDelInstalador_ApuntanAlPaqueteYALaCarpetaActual_ConRutasConEspacios()
        {
            var args = InstalacionDeActualizacion.ArgumentosDe(@"C:\Temp\mi paquete\paquete-2.4.0", @"C:\Users\Ana Pérez\AppData\Local\Programs\GocDeployManager\");
            Assert.That(args, Does.Contain("-File \"C:\\Temp\\mi paquete\\paquete-2.4.0\\install.ps1\""));
            Assert.That(args, Does.Contain("-Destino \"C:\\Users\\Ana Pérez\\AppData\\Local\\Programs\\GocDeployManager\""));
            Assert.That(args, Does.Contain("-Reiniciar"));
            Assert.That(args, Does.Contain("-SinAccesos"));
        }

        [Test]
        public void UnaCopiaDeDesarrollo_NoSeActualizaSola()
        {
            Assert.That(InstalacionDeActualizacion.EsAplicacionInstalada(), Is.False, "las pruebas corren sin uninstall.ps1 junto al exe");
        }
    }
}
