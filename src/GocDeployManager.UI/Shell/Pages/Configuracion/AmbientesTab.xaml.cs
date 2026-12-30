using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Domain.Entities;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class AmbientesTab : UserControl
    {
        private sealed class Fila
        {
            public string Nombre { get; set; }
            public string SistemasTexto { get; set; }
            public Ambiente Entidad { get; set; }
        }

        private readonly Bootstrapper _bootstrapper;
        private readonly ObservableCollection<AmbienteSistemaEditable> _sistemas = new ObservableCollection<AmbienteSistemaEditable>();
        private List<Ambiente> _actuales = new List<Ambiente>();

        public AmbientesTab(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();
            gridSistemas.ItemsSource = _sistemas;
            Cargar();
        }

        private void Cargar(string seleccionar = null)
        {
            try
            {
                _actuales = _bootstrapper.Ambientes.ObtenerTodos().ToList();
            }
            catch (Exception ex)
            {
                MostrarFormulario(null);
                Ayudas.Mostrar(barra, ex.Message);
                return;
            }

            var filas = _actuales.Select(a => new Fila
            {
                Nombre = a.Nombre,
                SistemasTexto = string.Join(", ", a.Sistemas.Select(s => s.Sistema.Codigo)),
                Entidad = a,
            }).ToList();

            lista.ItemsSource = filas;
            var elegida = filas.FirstOrDefault(f => string.Equals(f.Nombre, seleccionar, StringComparison.OrdinalIgnoreCase))
                          ?? filas.FirstOrDefault();
            if (elegida != null) lista.SelectedItem = elegida; else MostrarFormulario(null);
        }

        private void Lista_SelectionChanged(object sender, SelectionChangedEventArgs e)
            => MostrarFormulario((lista.SelectedItem as Fila)?.Entidad);

        private void MostrarFormulario(Ambiente ambiente)
        {
            Ayudas.Limpiar(barra);
            _sistemas.Clear();
            if (ambiente == null)
            {
                formulario.Visibility = Visibility.Collapsed;
                placeholder.Visibility = Visibility.Visible;
                txtNombre.Text = string.Empty;
                return;
            }

            placeholder.Visibility = Visibility.Collapsed;
            formulario.Visibility = Visibility.Visible;
            txtNombre.Text = ambiente.Nombre;
            foreach (var s in ambiente.Sistemas)
                _sistemas.Add(new AmbienteSistemaEditable { Codigo = s.Sistema.Codigo, Nombre = s.Sistema.Nombre, RutaDestino = s.RutaDestino });
        }

        private void Nuevo_Click(object sender, RoutedEventArgs e)
        {
            lista.SelectedItem = null;
            placeholder.Visibility = Visibility.Collapsed;
            formulario.Visibility = Visibility.Visible;
            Ayudas.Limpiar(barra);
            txtNombre.Text = string.Empty;
            _sistemas.Clear();
            txtNombre.Focus();
        }

        private void ExaminarDestino_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AmbienteSistemaEditable fila) return;

            var dialogo = new Microsoft.Win32.OpenFolderDialog { Title = $"Carpeta de destino de {fila.Nombre}" };
            // Una ruta de red (\\servidor\...) que aún no existe o no responde no debe bloquear el diálogo.
            try
            {
                if (!string.IsNullOrWhiteSpace(fila.RutaDestino) && System.IO.Directory.Exists(fila.RutaDestino))
                    dialogo.InitialDirectory = fila.RutaDestino;
            }
            catch (System.Exception) { }

            if (dialogo.ShowDialog(Window.GetWindow(this)) == true)
                fila.RutaDestino = dialogo.FolderName;
        }

        private void AgregarSistema_Click(object sender, RoutedEventArgs e)
        {
            var nuevo = new AmbienteSistemaEditable();
            _sistemas.Add(nuevo);
            gridSistemas.SelectedItem = nuevo;
            gridSistemas.ScrollIntoView(nuevo);
        }

        private void QuitarSistema_Click(object sender, RoutedEventArgs e)
        {
            gridSistemas.CommitEdit(DataGridEditingUnit.Row, true);
            if (gridSistemas.SelectedItem is AmbienteSistemaEditable s) _sistemas.Remove(s);
        }

        private void Guardar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            gridSistemas.CommitEdit(DataGridEditingUnit.Row, true);

            var nombre = txtNombre.Text.Trim();
            if (nombre.Length == 0) { Ayudas.Mostrar(barra, "El nombre del ambiente es obligatorio."); return; }

            var validos = _sistemas.Where(s => !string.IsNullOrWhiteSpace(s.Codigo)).ToList();
            if (validos.Count == 0) { Ayudas.Mostrar(barra, "Agrega al menos un sistema con código válido."); return; }

            Ambiente nuevo;
            try
            {
                nuevo = new Ambiente(nombre, validos.Select(s => new AmbienteSistema(
                    new Sistema(s.Codigo.Trim(), string.IsNullOrWhiteSpace(s.Nombre) ? s.Codigo.Trim() : s.Nombre.Trim()),
                    s.RutaDestino ?? string.Empty)));
            }
            catch (ArgumentException ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
                return;
            }

            var actualizada = _actuales
                .Where(a => !string.Equals(a.Nombre, nuevo.Nombre, StringComparison.OrdinalIgnoreCase))
                .Append(nuevo).ToList();

            var resultado = _bootstrapper.Ambientes.Guardar(actualizada);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar(nombre);
            Ayudas.Exito(barra, $"Ambiente '{nombre}' guardado correctamente.");
        }

        private async void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            if (!(lista.SelectedItem is Fila fila))
            {
                Ayudas.Mostrar(barra, "Selecciona un ambiente de la lista para eliminar.", InfoBarSeverity.Warning);
                return;
            }

            if (!await Ayudas.ConfirmarAsync("Eliminar ambiente", $"¿Eliminar el ambiente '{fila.Nombre}'? Esta acción no se puede deshacer."))
                return;

            var actualizada = _actuales
                .Where(a => !string.Equals(a.Nombre, fila.Nombre, StringComparison.OrdinalIgnoreCase)).ToList();
            var resultado = _bootstrapper.Ambientes.Guardar(actualizada);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar();
        }
    }
}
