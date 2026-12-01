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
            InitializeComponent();

            // Auto-scroll al último mensaje de la salida.
            ((INotifyCollectionChanged)_vm.Log).CollectionChanged += (s, e) =>
            {
                if (_vm.Log.Count > 0)
                    listaLog.ScrollIntoView(_vm.Log[_vm.Log.Count - 1]);
            };

            // Al volver a la pantalla, refresca ambientes/ramas (pudieron cambiar en Configuración).
            Loaded += (s, e) => _vm.Recargar();
        }
    }
}
