using System.Windows.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class GeneralTab : UserControl
    {
        public GeneralTab(Bootstrapper bootstrapper)
        {
            InitializeComponent();
            txtClonado.Text = bootstrapper.RutaClonado;
            txtTemporales.Text = bootstrapper.RutaTemporales;
            txtLogs.Text = bootstrapper.RutaLogs;
            txtConfiguracion.Text = bootstrapper.RutaConfiguracion;
            txtMsBuild.Text = bootstrapper.RutaMsBuildExe;
            txtGit.Text = bootstrapper.RutaGitExe;
            txtConexion.Text = bootstrapper.CadenaConexionEnmascarada;
        }
    }
}
