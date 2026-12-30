using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NUnit.Framework;

namespace GocDeployManager.UI.Tests
{
    /// <summary>
    /// Todo lo de WPF vive en UN hilo STA con la aplicación real (<c>App.xaml</c>: temas y estilos de WPF UI): las pruebas le
    /// envían trabajo y esperan. Así las pantallas se construyen, miden y dibujan igual que en la aplicación.
    /// </summary>
    internal static class HiloUi
    {
        private static Dispatcher _dispatcher;
        private static readonly object Candado = new object();
        private static readonly EscuchaDeBindings _bindings = new EscuchaDeBindings();
        public static string CarpetaPreferencias { get; private set; }

        public static EscuchaDeBindings Bindings => _bindings;

        public static void Iniciar()
        {
            lock (Candado)
            {
                if (_dispatcher != null) return;

                // Las preferencias (tema, carpetas locales) van a una carpeta de prueba: nunca las del usuario real.
                CarpetaPreferencias = Path.Combine(Path.GetTempPath(), "GocDeployUiTests-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(CarpetaPreferencias);
                Environment.SetEnvironmentVariable("GOCDEPLOY_PREFERENCIAS", CarpetaPreferencias);

                Exception fallo = null;
                var listo = new ManualResetEventSlim();
                var hilo = new Thread(() =>
                {
                    try
                    {
                        var app = new GocDeployManager.UI.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                        app.InitializeComponent();
                        _bindings.Activar();
                        _dispatcher = Dispatcher.CurrentDispatcher;
                    }
                    catch (Exception ex) { fallo = ex; }
                    listo.Set();
                    if (fallo == null) Dispatcher.Run();
                }) { IsBackground = true, Name = "UI de pruebas" };
                hilo.SetApartmentState(ApartmentState.STA);
                hilo.Start();
                listo.Wait();
                if (fallo != null) throw new InvalidOperationException("No se pudo iniciar la aplicación WPF de pruebas: " + fallo, fallo);
            }
        }

        public static void Ejecutar(Action accion) => _dispatcher.Invoke(accion);

        public static T Ejecutar<T>(Func<T> funcion) => _dispatcher.Invoke(funcion);

        public static Task EjecutarAsync(Func<Task> funcion) => _dispatcher.InvokeAsync(funcion).Task.Unwrap();

        /// <summary>Deja que WPF termine de medir, dibujar y procesar lo pendiente (enlaces, cargas en segundo plano).</summary>
        public static void Reposar() => _dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        /// <summary>Espera, procesando la interfaz, a que se cumpla una condición (p. ej. una consulta en segundo plano).</summary>
        public static bool EsperarHasta(Func<bool> condicion, int milisegundos = 10000)
        {
            var reloj = Stopwatch.StartNew();
            while (reloj.ElapsedMilliseconds < milisegundos)
            {
                Reposar();
                if (Ejecutar(condicion)) return true;
                Thread.Sleep(50);
            }
            return Ejecutar(condicion);
        }

        public static string CarpetaCapturas()
        {
            var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
            while (carpeta != null && !File.Exists(Path.Combine(carpeta.FullName, "GocDeployManager.slnx")))
                carpeta = carpeta.Parent;
            var destino = Path.Combine(carpeta?.FullName ?? Path.GetTempPath(), "artifacts", "ui-screenshots");
            Directory.CreateDirectory(destino);
            return destino;
        }

        /// <summary>Muestra el contenido en una ventana fuera de pantalla, lo deja asentarse y lo ejecuta; al terminar la cierra.</summary>
        public static T EnVentana<T>(FrameworkElement contenido, Func<Window, T> prueba, double ancho = 1180, double alto = 780)
        {
            return Ejecutar(() =>
            {
                var ventana = new Window
                {
                    Width = ancho, Height = alto, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -30000, Top = 0, Content = new System.Windows.Controls.ScrollViewer { Content = EnMarco(contenido), VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto },
                };
                if (System.Windows.Application.Current.TryFindResource("ApplicationBackgroundBrush") is Brush fondo) ventana.Background = fondo;
                ventana.Show();
                try
                {
                    Reposar();
                    return prueba(ventana);
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        // Una Page solo puede vivir dentro de un Frame (como en el NavigationView de la aplicación).
        private static FrameworkElement EnMarco(FrameworkElement contenido) =>
            contenido is System.Windows.Controls.Page pagina
                ? new System.Windows.Controls.Frame { Content = pagina, NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden }
                : contenido;

        public static void Capturar(Visual visual, string nombre)
        {
            Reposar();
            var elemento = (FrameworkElement)visual;
            var ancho = Math.Max(1, (int)elemento.ActualWidth);
            var alto = Math.Max(1, (int)elemento.ActualHeight);

            // Sin fondo la imagen sale transparente y el texto claro del tema oscuro se pierde: se pinta primero el fondo de la aplicación.
            var fondo = System.Windows.Application.Current.TryFindResource("ApplicationBackgroundBrush") as Brush
                        ?? new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
            var pintura = new DrawingVisual();
            using (var dc = pintura.RenderOpen())
                dc.DrawRectangle(fondo, null, new Rect(0, 0, ancho, alto));

            var imagen = new RenderTargetBitmap(ancho, alto, 96, 96, PixelFormats.Pbgra32);
            imagen.Render(pintura);
            imagen.Render(visual);
            var codificador = new PngBitmapEncoder();
            codificador.Frames.Add(BitmapFrame.Create(imagen));
            using (var archivo = File.Create(Path.Combine(CarpetaCapturas(), nombre + ".png")))
                codificador.Save(archivo);
        }
    }

    /// <summary>Recoge los errores de enlace de datos de WPF (propiedad inexistente, tipo incorrecto...) que de otro modo pasan en silencio.</summary>
    internal sealed class EscuchaDeBindings : System.Diagnostics.TraceListener
    {
        private readonly System.Collections.Generic.List<string> _mensajes = new System.Collections.Generic.List<string>();

        public void Activar()
        {
            System.Diagnostics.PresentationTraceSources.Refresh();
            var fuente = System.Diagnostics.PresentationTraceSources.DataBindingSource;
            fuente.Switch.Level = System.Diagnostics.SourceLevels.Warning;
            fuente.Listeners.Add(this);
        }

        public System.Collections.Generic.IReadOnlyList<string> Mensajes { get { lock (_mensajes) return _mensajes.ToArray(); } }
        public void Limpiar() { lock (_mensajes) _mensajes.Clear(); }

        public override void TraceEvent(System.Diagnostics.TraceEventCache c, string fuente, System.Diagnostics.TraceEventType tipo, int id, string mensaje)
        {
            if (tipo <= System.Diagnostics.TraceEventType.Warning) lock (_mensajes) _mensajes.Add(mensaje);
        }

        public override void TraceEvent(System.Diagnostics.TraceEventCache c, string fuente, System.Diagnostics.TraceEventType tipo, int id, string formato, params object[] args)
        {
            if (tipo <= System.Diagnostics.TraceEventType.Warning)
                lock (_mensajes) _mensajes.Add(args == null || args.Length == 0 ? formato : string.Format(formato, args));
        }

        public override void Write(string mensaje) { }
        public override void WriteLine(string mensaje) { }
    }

    [SetUpFixture]
    public class ConfiguracionGlobalUi
    {
        [OneTimeSetUp]
        public void Iniciar() => HiloUi.Iniciar();

        [OneTimeTearDown]
        public void Limpiar()
        {
            // Las preferencias de prueba viven en una carpeta temporal propia de esta ejecución.
            try { if (HiloUi.CarpetaPreferencias != null) Directory.Delete(HiloUi.CarpetaPreferencias, true); } catch { }
        }
    }
}
