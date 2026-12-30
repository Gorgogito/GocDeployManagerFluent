using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.UI.Login;
using GocDeployManager.UI.Shell;
using GocDeployManager.UI.Shell.Pages;
using NUnit.Framework;

namespace GocDeployManager.UI.Tests
{
    /// <summary>
    /// Cada pantalla se construye, se muestra y se dibuja con la aplicación real sobre una base de prueba. Falla si la XAML
    /// no carga, si algún enlace de datos no resuelve (error que WPF calla) o si algo lanza una excepción; además deja una
    /// captura PNG en artifacts\ui-screenshots para revisarlas a ojo.
    /// </summary>
    [TestFixture]
    public class PantallasTests
    {
        private EntornoUi _e;

        [OneTimeSetUp]
        public void Preparar()
        {
            if (!EntornoUi.HerramientasDisponibles())
                Assert.Ignore("Se necesita git y el MSBuild de .NET Framework para armar el entorno de pruebas.");
            _e = new EntornoUi();
        }

        [OneTimeTearDown]
        public void Limpiar() => _e?.Dispose();

        [SetUp]
        public void SetUp() => HiloUi.Bindings.Limpiar();

        /// <summary>
        /// Avisos de enlace que WPF emite de forma transitoria y que no son errores: las páginas enlazan su alto al ScrollViewer que las
        /// contiene y el enlace se evalúa un instante antes de que la página esté dentro de él (se resuelve al insertarla; el alto
        /// resultante se comprueba aparte en <see cref="Shell_NavegaPorTodasLasPantallas"/>, con el NavigationView real).
        /// </summary>
        private static bool EsTransitorio(string mensaje) =>
            mensaje.Contains("AncestorType='System.Windows.Controls.ScrollViewer'") && mensaje.Contains("Path=ViewportHeight");

        private void SinErroresDeBinding()
        {
            HiloUi.Reposar();
            var reales = HiloUi.Bindings.Mensajes.Where(m => !EsTransitorio(m)).ToList();
            Assert.That(reales, Is.Empty, "Errores de enlace de datos:\n" + string.Join("\n---\n", reales));
        }


        [Test]
        public void Despliegue_SeMuestraSinErrores()
        {
            HiloUi.EnVentana(HiloUi.Ejecutar(() => new DespliegueView(_e.Bootstrapper, _e.Sesion)), v =>
            {
                HiloUi.Capturar((FrameworkElement)v.Content, "despliegue");
                return 0;
            });
            SinErroresDeBinding();
        }

        [Test]
        public void Historial_SeMuestraSinErrores_ConLosDespliegueRegistrados()
        {
            var filas = HiloUi.EnVentana(HiloUi.Ejecutar(() => new HistorialView(_e.Bootstrapper, _e.Sesion)), v =>
            {
                HiloUi.Reposar();
                HiloUi.Capturar((FrameworkElement)v.Content, "historial");
                var grid = ArbolVisual.Primero<DataGrid>((DependencyObject)v.Content);
                return grid?.Items.Count ?? -1;
            });
            Assert.That(filas, Is.EqualTo(3), "las tres filas de historial sembradas");
            SinErroresDeBinding();
        }

        [Test]
        public void Configuracion_TodasLasPestanasSeMuestranSinErrores()
        {
            var pestanas = HiloUi.EnVentana(HiloUi.Ejecutar(() => new ConfiguracionView(_e.Bootstrapper, _e.Sesion)), v =>
            {
                var tabs = ArbolVisual.Primero<TabControl>((DependencyObject)v.Content);
                var nombres = new List<string>();
                for (var i = 0; i < tabs.Items.Count; i++)
                {
                    tabs.SelectedIndex = i;
                    HiloUi.Reposar();
                    var nombre = ((TabItem)tabs.Items[i]).Header.ToString();
                    nombres.Add(nombre);
                    HiloUi.Capturar((FrameworkElement)v.Content, "configuracion-" + nombre.ToLowerInvariant());
                }
                return nombres;
            });
            Assert.That(pestanas, Is.EqualTo(new[] { "Usuarios", "Ambientes", "Sistemas", "Ramas", "Exclusiones", "General" }));
            SinErroresDeBinding();
        }


        [Test]
        public void Shell_NavegaPorTodasLasPantallas_ConElAltoDeLaPaginaAjustado()
        {
            HiloUi.Ejecutar(() =>
            {
                var shell = new ShellWindow(_e.Bootstrapper, _e.Sesion)
                {
                    Width = 1280, Height = 800, Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                };
                shell.Show();
                try
                {
                    HiloUi.EsperarHasta(() => ArbolVisual.Primero<DespliegueView>(shell) != null);
                    var despliegue = ArbolVisual.Primero<DespliegueView>(shell);
                    Assert.That(despliegue, Is.Not.Null, "al abrir, el shell muestra la pantalla de Despliegue");

                    // El alto de la página sale del ScrollViewer del NavigationView: no debe quedar sin resolver ni exceder el área visible.
                    var raiz = (Border)despliegue.Content;
                    DependencyObject padre = despliegue;
                    ScrollViewer visor = null;
                    while (padre != null && visor == null) { padre = System.Windows.Media.VisualTreeHelper.GetParent(padre); visor = padre as ScrollViewer; }
                    Assert.That(visor, Is.Not.Null, "la página vive dentro de un ScrollViewer del NavigationView");
                    Assert.That(raiz.Height, Is.EqualTo(visor.ViewportHeight).Within(1), "la página toma el alto visible");
                    HiloUi.Capturar(shell, "shell-despliegue");

                    var navegacion = (Wpf.Ui.Controls.NavigationView)shell.FindName("navegacion");
                    foreach (var (tipo, nombre) in new[] { (typeof(HistorialView), "shell-historial"), (typeof(ConfiguracionView), "shell-configuracion") })
                    {
                        navegacion.Navigate(tipo);
                        Assert.That(HiloUi.EsperarHasta(() => ArbolVisual.Todos<Page>(shell).Any(p => p.GetType() == tipo)), Is.True,
                            $"el shell navegó a {tipo.Name}");
                        HiloUi.Capturar(shell, nombre);
                    }

                    // Volver a Despliegue conserva la página (un despliegue en curso no se pierde al navegar).
                    navegacion.Navigate(typeof(DespliegueView));
                    HiloUi.EsperarHasta(() => ArbolVisual.Primero<DespliegueView>(shell) != null);
                    Assert.That(ArbolVisual.Primero<DespliegueView>(shell), Is.SameAs(despliegue));
                }
                finally { shell.Close(); }
            });
            SinErroresDeBinding();
        }
        [Test]
        public void ConfirmarCritico_SeMuestraSinErrores()
        {
            var resumen = new ResumenDespliegue
            {
                Ambiente = "Producción", Origen = "GOC-00123 · rama feature/GOC-00123",
                Sistemas = new[] { ("SIT", @"\\srv\prod\SIT"), ("IDI", @"\\srv\prod\IDI") },
            };
            HiloUi.Ejecutar(() =>
            {
                var ventana = new ConfirmarCriticoWindow(resumen) { Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                ventana.Show();
                HiloUi.Reposar();
                HiloUi.Capturar(ventana, "confirmar-critico");
                ventana.Close();
            });
            SinErroresDeBinding();
        }

        [Test]
        public void Respaldos_SeMuestraSinErrores()
        {
            HiloUi.Ejecutar(() =>
            {
                var ventana = new RespaldosWindow(_e.Bootstrapper, _e.Sesion) { Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                ventana.Show();
                HiloUi.Reposar();
                HiloUi.Capturar(ventana, "respaldos");
                ventana.Close();
            });
            SinErroresDeBinding();
        }

        [Test]
        public void Login_SeMuestraSinErrores()
        {
            HiloUi.Ejecutar(() =>
            {
                var ventana = new LoginWindow(_e.Bootstrapper) { Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                ventana.Show();
                HiloUi.Reposar();
                HiloUi.Capturar(ventana, "login");
                ventana.Close();
            });
            SinErroresDeBinding();
        }
    }
}
