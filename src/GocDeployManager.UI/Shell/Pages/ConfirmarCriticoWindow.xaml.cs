using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GocDeployManager.Application.Deploy;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages
{
    /// <summary>Lo que el operador está a punto de hacer, para mostrarlo antes de confirmar.</summary>
    public sealed class ResumenDespliegue
    {
        public string Ambiente { get; init; }
        public string Origen { get; init; }
        public bool EsCarpetaLocal { get; init; }

        /// <summary>Qué se va a hacer: «Desplegar» o «Revertir» (titula la ventana y el botón).</summary>
        public string Verbo { get; init; } = "Desplegar";
        public IReadOnlyList<(string Nombre, string Destino)> Sistemas { get; init; }
    }

    /// <summary>Exige escribir el nombre del ambiente: evita el clic automático en Producción.</summary>
    public partial class ConfirmarCriticoWindow : FluentWindow
    {
        private readonly string _ambiente;

        public ConfirmarCriticoWindow(ResumenDespliegue resumen)
        {
            _ambiente = resumen.Ambiente;
            InitializeComponent();
            Loaded += (s, e) => GocDeployManager.UI.Tema.TemaManager.Registrar(this);

            lblTitulo.Text = $"{resumen.Verbo} en {resumen.Ambiente}";
            btnConfirmar.Content = resumen.Verbo;
            lblOrigen.Text = resumen.Origen;
            listaSistemas.ItemsSource = resumen.Sistemas.Select(s => new { s.Nombre, s.Destino }).ToList();
            lblPide.Text = $"Para continuar, escribe el nombre del ambiente: {resumen.Ambiente}";
            txtConfirmacion.PlaceholderText = resumen.Ambiente;

            if (resumen.EsCarpetaLocal)
            {
                lblAdvertencia.Text = "Atención: se desplegará desde una carpeta de este equipo, sin git. Puede contener cambios que no están en el repositorio.";
                lblAdvertencia.Visibility = Visibility.Visible;
            }

            Loaded += (s, e) => txtConfirmacion.Focus();
        }

        private void Texto_Changed(object sender, TextChangedEventArgs e) =>
            btnConfirmar.IsEnabled = AmbientesCriticos.Coincide(txtConfirmacion.Text, _ambiente);

        private void Texto_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && btnConfirmar.IsEnabled)
                Confirmar_Click(sender, e);
        }

        private void Confirmar_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
