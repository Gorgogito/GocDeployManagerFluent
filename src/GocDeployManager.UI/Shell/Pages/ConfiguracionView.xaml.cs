using System.Windows.Controls;
using GocDeployManager.Application.Auth;

namespace GocDeployManager.UI.Shell.Pages
{
    public partial class ConfiguracionView : Page
    {
        public ConfiguracionView(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            InitializeComponent();
            lblSesion.Text = "Sesión: " + sesion.Usuario.NombreVisible + " (pendiente de portar)";
        }
    }
}
