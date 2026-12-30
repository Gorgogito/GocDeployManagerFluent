using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Domain.Entities;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class GeneralTab : UserControl
    {
        private readonly Bootstrapper _bootstrapper;

        public GeneralTab(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();
            txtClonado.Text = bootstrapper.RutaClonado;
            txtTemporales.Text = bootstrapper.RutaTemporales;
            txtLogs.Text = bootstrapper.RutaLogs;
            txtConfiguracion.Text = bootstrapper.RutaConfiguracion;
            txtMsBuild.Text = bootstrapper.RutaMsBuildExe;
            txtGit.Text = bootstrapper.RutaGitExe;
            txtConexion.Text = bootstrapper.CadenaConexionEnmascarada;
            txtCorreo.Text = bootstrapper.EstadoCorreo;
            txtTeams.Text = bootstrapper.EstadoTeams;
            txtPolitica.Text = bootstrapper.EstadoPolitica;
            btnProbarAvisos.IsEnabled = bootstrapper.NotificadorDePrueba.HayCanales;
            txtVersion.Text = Bootstrapper.VersionActual.ToString();
            txtOrigenActualizaciones.Text = bootstrapper.Actualizador?.Origen ?? "(no configurado: defina Actualizacion:Origen en appsettings.local.json)";
            btnBuscarActualizacion.IsEnabled = bootstrapper.Actualizador != null;
        }

        private async void BuscarActualizacion_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is ShellWindow shell) await shell.BuscarActualizacionAsync(avisarSiEstaAlDia: true);
        }

        private async void ProbarAvisos_Click(object sender, RoutedEventArgs e)
        {
            btnProbarAvisos.IsEnabled = false;
            barraAvisos.IsOpen = false;
            try
            {
                var prueba = Despliegue.RegistrarExitoso(
                    Environment.UserName, Environment.UserName, Environment.MachineName, "PRUEBA", "mensaje-de-prueba",
                    "Ambiente de prueba", new[] { "SIT" }, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1),
                    "Mensaje de prueba enviado desde Configuración › General. No corresponde a un despliegue real.");

                var resultado = await Task.Run(() => _bootstrapper.NotificadorDePrueba.Enviar(prueba));

                barraAvisos.Severity = resultado.IsSuccess ? InfoBarSeverity.Success : InfoBarSeverity.Error;
                barraAvisos.Title = resultado.IsSuccess ? "Mensaje enviado" : "No se pudo enviar";
                barraAvisos.Message = resultado.IsSuccess
                    ? "Revisa el buzón o el canal de Teams: debería llegar en unos segundos."
                    : resultado.Error;
                barraAvisos.IsOpen = true;
            }
            finally
            {
                btnProbarAvisos.IsEnabled = true;
            }
        }
    }
}
