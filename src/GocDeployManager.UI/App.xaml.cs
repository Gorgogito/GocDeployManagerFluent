using System;
using System.Windows;
using GocDeployManager.UI.Login;
using GocDeployManager.UI.Tema;

namespace GocDeployManager.UI
{
    public partial class App : System.Windows.Application
    {
        private Bootstrapper _bootstrapper;

        protected override void OnExit(ExitEventArgs e)
        {
            // Un aviso por correo o Teams puede estar en camino: se le da un margen corto antes de cerrar.
            try { _bootstrapper?.EsperarAvisos(TimeSpan.FromSeconds(10)); }
            catch (Exception) { }
            base.OnExit(e);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Último recurso: muestra el error en vez de cerrar la app sin explicación.
            DispatcherUnhandledException += (s, args) =>
            {
                var detalle = args.Exception.InnerException?.Message ?? args.Exception.Message;
                MessageBox.Show(args.Exception.Message + (detalle != args.Exception.Message ? "\n\n" + detalle : string.Empty),
                    "Error inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };

            Bootstrapper bootstrapper;
            try
            {
                bootstrapper = new Bootstrapper();
                _bootstrapper = bootstrapper;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "No se pudo iniciar GocDeployManager", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            Actualizacion.InstalacionDeActualizacion.LimpiarRestos();
            TemaManager.Iniciar();
            new LoginWindow(bootstrapper).Show();
        }
    }
}
