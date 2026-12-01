using System;
using System.Windows;
using GocDeployManager.UI.Login;

namespace GocDeployManager.UI
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            Bootstrapper bootstrapper;
            try
            {
                bootstrapper = new Bootstrapper();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "No se pudo iniciar GocDeployManager", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            new LoginWindow(bootstrapper).Show();
        }
    }
}
