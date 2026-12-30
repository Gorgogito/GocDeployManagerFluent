using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using GocDeployManager.UI.Shell;
using GocDeployManager.UI.Shell.Pages;
using GocDeployManager.UI.Tema;
using NUnit.Framework;

namespace GocDeployManager.UI.Tests
{
    [TestFixture]
    public class TemasTests
    {
        private EntornoUi _e;

        [SetUp]
        public void SetUp()
        {
            if (!EntornoUi.HerramientasDisponibles()) Assert.Ignore("Se necesita git y MSBuild.");
            _e = new EntornoUi();
            HiloUi.Bindings.Limpiar();
        }

        [TearDown]
        public void TearDown()
        {
            HiloUi.Ejecutar(() => TemaManager.Establecer(CatalogoDeTemas.IdSistema));
            _e?.Dispose();
        }

        [Test]
        public void ElCatalogo_ConservaClaroYOscuro_ConSusIdsDeSiempre_YTieneIdsUnicos()
        {
            Assert.That(CatalogoDeTemas.Todos.Select(t => t.Id), Is.Unique);
            Assert.That(CatalogoDeTemas.Todos.Select(t => t.Id), Does.Contain("Sistema").And.Contain("Claro").And.Contain("Oscuro"));
            Assert.That(CatalogoDeTemas.Todos.Count, Is.GreaterThanOrEqualTo(11));
            Assert.That(CatalogoDeTemas.Buscar("Claro").EsPersonalizado, Is.False);
            Assert.That(CatalogoDeTemas.Buscar("Oscuro").EsPersonalizado, Is.False);
            Assert.That(CatalogoDeTemas.Buscar("ya-no-existe"), Is.SameAs(CatalogoDeTemas.Sistema), "una preferencia vieja o dañada vuelve a Sistema");
        }

        [Test]
        public void Establecer_AplicaElFondoYElAcento_YClaroOscuroNoArrastranNada()
        {
            HiloUi.Ejecutar(() =>
            {
                var recursos = System.Windows.Application.Current.Resources;
                Color Fondo() => ((SolidColorBrush)recursos["ApplicationBackgroundBrush"]).Color;

                TemaManager.Establecer("Oceano");
                Assert.That(Fondo(), Is.EqualTo(Color.FromRgb(0x0B, 0x1A, 0x2B)));

                TemaManager.Establecer("Oscuro");
                Assert.That(Fondo(), Is.EqualTo(Color.FromRgb(0x20, 0x20, 0x20)), "el oscuro estándar vuelve a ser el de WPF UI");

                TemaManager.Establecer("Menta");
                Assert.That(Fondo(), Is.EqualTo(Color.FromRgb(0xEA, 0xF6, 0xF3)));

                TemaManager.Establecer("Claro");
                Assert.That(Fondo(), Is.EqualTo(Color.FromRgb(0xFA, 0xFA, 0xFA)), "el claro estándar vuelve a ser el de WPF UI");
            });
        }

        [Test]
        public void Establecer_SeRecuerdaEnLasPreferencias_YUnIdDesconocidoNoRompeElInicio()
        {
            var ruta = Path.Combine(System.Environment.GetEnvironmentVariable("GOCDEPLOY_PREFERENCIAS"), "preferencias.json");
            HiloUi.Ejecutar(() => TemaManager.Establecer("Bosque"));
            Assert.That(File.ReadAllText(ruta), Does.Contain("Bosque"));

            File.WriteAllText(ruta, "{\"Tema\":\"TemaQueYaNoExiste\"}");
            HiloUi.Ejecutar(() => TemaManager.Iniciar());
            Assert.That(TemaManager.Actual.Id, Is.EqualTo("Sistema"));

            File.WriteAllText(ruta, "{\"Tema\":\"Oscuro\"}"); // formato de las versiones anteriores
            HiloUi.Ejecutar(() => TemaManager.Iniciar());
            Assert.That(TemaManager.Actual.Id, Is.EqualTo("Oscuro"));
        }

        [Test]
        public void TodosLosTemas_PintanTodasLasPantallasSinErroresDeBinding_YDejanCapturas()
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
                    foreach (var tema in CatalogoDeTemas.Todos)
                    {
                        TemaManager.Establecer(tema.Id);
                        HiloUi.Reposar();
                        Assert.That(shell.WindowBackdropType, Is.EqualTo(tema.EsPersonalizado ? Wpf.Ui.Controls.WindowBackdropType.None : Wpf.Ui.Controls.WindowBackdropType.Mica), tema.Id);
                        HiloUi.Capturar(shell, "tema-" + tema.Id);
                        if (tema.Fondo.HasValue)
                            Assert.That(((SolidColorBrush)shell.Background).Color, Is.EqualTo(tema.Fondo.Value), "la ventana toma el fondo del tema " + tema.Id);
                    }

                    // Volver a un tema estándar desde uno propio no deja el fondo anterior.
                    foreach (var estandar in new[] { "Oscuro", "Claro" })
                    {
                        TemaManager.Establecer("Oceano");
                        TemaManager.Establecer(estandar);
                        HiloUi.Reposar();
                        var fondo = ((SolidColorBrush)shell.Background)?.Color;
                        Assert.That(fondo, Is.Not.EqualTo(Color.FromRgb(0x0B, 0x1A, 0x2B)), "tras Oceano → " + estandar);
                        Assert.That(shell.WindowBackdropType, Is.EqualTo(Wpf.Ui.Controls.WindowBackdropType.Mica));
                        HiloUi.Capturar(shell, "tema-vuelta-" + estandar);
                    }
                }
                finally { shell.Close(); }
            });
            Assert.That(HiloUi.Bindings.Mensajes.Where(m => !m.Contains("ViewportHeight")), Is.Empty);
        }
    }
}
