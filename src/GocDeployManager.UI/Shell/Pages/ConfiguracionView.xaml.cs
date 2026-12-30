using System.Windows.Controls;
using GocDeployManager.Application.Auth;
using GocDeployManager.UI.Shell.Pages.Configuracion;

namespace GocDeployManager.UI.Shell.Pages
{
    public partial class ConfiguracionView : Page
    {
        public ConfiguracionView(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            InitializeComponent();

            // Defensa en profundidad: aunque el menú oculta esta sección, no se construye sin permiso.
            if (!sesion.Usuario.PuedeAdministrar)
            {
                Content = new TextBlock { Text = "Solo un administrador puede acceder a Configuración.", Margin = new System.Windows.Thickness(32) };
                return;
            }

            pestanas.Items.Add(new TabItem { Header = "Usuarios", Content = new UsuariosTab(bootstrapper) });
            pestanas.Items.Add(new TabItem { Header = "Ambientes", Content = new AmbientesTab(bootstrapper) });
            pestanas.Items.Add(new TabItem { Header = "Sistemas", Content = new SistemasTab(bootstrapper) });
            pestanas.Items.Add(new TabItem { Header = "Ramas", Content = new RamasTab(bootstrapper) });
            pestanas.Items.Add(new TabItem { Header = "Exclusiones", Content = new ExclusionesTab(bootstrapper, sesion.Usuario.NombreUsuario) });
            pestanas.Items.Add(new TabItem { Header = "General", Content = new GeneralTab(bootstrapper) });
        }
    }
}
