using System.Collections.Specialized;
using System.Windows.Controls;
using GocDeployManager.Application.Auth;

namespace GocDeployManager.UI.Shell.Pages
{
    public partial class DespliegueView : Page
    {
        private readonly DespliegueViewModel _vm;

        public DespliegueView(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            _vm = new DespliegueViewModel(bootstrapper, sesion);
            DataContext = _vm;
            _vm.ConfirmarCritico = resumen =>
                new ConfirmarCriticoWindow(resumen) { Owner = System.Windows.Window.GetWindow(this) }.ShowDialog() == true;
            _vm.AvisarFin = exito => AvisoDeFin.Avisar(System.Windows.Window.GetWindow(this), exito, bootstrapper.SonidoAlTerminar);
            InitializeComponent();

            // Auto-scroll al último mensaje de la salida (el de la vista filtrada, que puede ser otro).
            ((INotifyCollectionChanged)_vm.Log).CollectionChanged += (s, e) =>
                Dispatcher.BeginInvoke(new System.Action(() =>
                {
                    if (listaLog.Items.Count > 0)
                        listaLog.ScrollIntoView(listaLog.Items[listaLog.Items.Count - 1]);
                }), System.Windows.Threading.DispatcherPriority.Background);

            // Al volver a la pantalla, refresca ambientes/ramas (pudieron cambiar en Configuración).
            Loaded += (s, e) => _vm.Recargar();

            contenido.LayoutUpdated += (s, e) => AjustarAlto();

            // Al iniciar, deja a la vista el progreso y la salida.
            _vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(DespliegueViewModel.EstaDesplegando) && _vm.EstaDesplegando)
                    desplazamiento.ScrollToEnd();
            };
        }

        private const double AltoMinimoSalida = 200;

        // El contenido ocupa el área visible; solo la supera si la salida quedaría demasiado baja.
        private void AjustarAlto()
        {
            var filas = contenido.RowDefinitions;
            var fijo = 0.0;
            for (var i = 0; i < filas.Count - 1; i++)
                fijo += filas[i].ActualHeight;

            var alto = System.Math.Max(desplazamiento.ActualHeight, fijo + AltoMinimoSalida);
            if (alto > 0 && !(System.Math.Abs(contenido.Height - alto) < 0.5))
                contenido.Height = alto;
        }

        private void Copiar_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            var texto = _vm.TextoVisible();
            if (string.IsNullOrEmpty(texto)) return;
            try { System.Windows.Clipboard.SetText(texto); }
            catch (System.Runtime.InteropServices.COMException) { /* el portapapeles lo tiene otro programa: se puede reintentar */ }
        }

        private void Examinar_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if ((sender as System.Windows.FrameworkElement)?.DataContext is not SistemaSeleccion sistema) return;

            var dialogo = new Microsoft.Win32.OpenFolderDialog { Title = $"Carpeta del proyecto de {sistema.Nombre}" };
            if (System.IO.Directory.Exists(sistema.CarpetaLocal))
                dialogo.InitialDirectory = sistema.CarpetaLocal;

            if (dialogo.ShowDialog(System.Windows.Window.GetWindow(this)) == true)
                sistema.CarpetaLocal = dialogo.FolderName;
        }
    }
}
