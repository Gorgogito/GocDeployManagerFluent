using System.Threading.Tasks;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    /// <summary>Utilidades compartidas por las pestañas de Configuración.</summary>
    internal static class Ayudas
    {
        public static void Mostrar(InfoBar barra, string mensaje, InfoBarSeverity severidad = InfoBarSeverity.Error)
        {
            if (string.IsNullOrEmpty(mensaje))
            {
                barra.IsOpen = false;
                return;
            }
            barra.Severity = severidad;
            barra.Message = mensaje;
            barra.IsOpen = true;
        }

        public static void Exito(InfoBar barra, string mensaje) => Mostrar(barra, mensaje, InfoBarSeverity.Success);

        public static void Limpiar(InfoBar barra) => barra.IsOpen = false;

        public static async Task<bool> ConfirmarAsync(string titulo, string mensaje, string textoAccion = "Eliminar")
        {
            var dialogo = new Wpf.Ui.Controls.MessageBox
            {
                Title = titulo,
                Content = mensaje,
                PrimaryButtonText = textoAccion,
                CloseButtonText = "Cancelar",
            };
            var resultado = await dialogo.ShowDialogAsync();
            return resultado == Wpf.Ui.Controls.MessageBoxResult.Primary;
        }
    }

    public sealed class PatronEditable
    {
        public string Patron { get; set; } = string.Empty;
    }

    public sealed class RamaEditable
    {
        public string Nombre { get; set; } = string.Empty;
    }

    public sealed class AmbienteSistemaEditable : System.ComponentModel.INotifyPropertyChanged
    {
        private string _rutaDestino = string.Empty;

        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;

        public string RutaDestino
        {
            get => _rutaDestino;
            set
            {
                if (_rutaDestino == value) return;
                _rutaDestino = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(RutaDestino)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class PasoDeBuildEditable
    {
        public int Orden { get; set; }
        public string CarpetaProyecto { get; set; } = string.Empty;
        public string ParametrosMsBuild { get; set; } = string.Empty;
    }
}
