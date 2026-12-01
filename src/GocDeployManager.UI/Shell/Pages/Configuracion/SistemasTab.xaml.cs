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
    public partial class SistemasTab : UserControl
    {
        private sealed class Fila
        {
            public string Codigo { get; set; }
            public string RepositorioCorto { get; set; }
            public ConfiguracionSistema Entidad { get; set; }
        }

        private readonly Bootstrapper _bootstrapper;
        private readonly ObservableCollection<PasoDeBuildEditable> _pasos = new ObservableCollection<PasoDeBuildEditable>();
        private List<ConfiguracionSistema> _actuales = new List<ConfiguracionSistema>();

        public SistemasTab(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();
            gridPasos.ItemsSource = _pasos;
            Cargar();
        }

        private void Cargar(string seleccionar = null)
        {
            try
            {
                _actuales = _bootstrapper.Sistemas.ObtenerTodos().ToList();
            }
            catch (Exception ex)
            {
                MostrarFormulario(null);
                Ayudas.Mostrar(barra, ex.Message);
                return;
            }

            var filas = _actuales.Select(c => new Fila
            {
                Codigo = c.Sistema.Codigo,
                RepositorioCorto = AcortarUrl(c.RepositorioUrl),
                Entidad = c,
            }).ToList();

            lista.ItemsSource = filas;
            var elegida = filas.FirstOrDefault(f => string.Equals(f.Codigo, seleccionar, StringComparison.OrdinalIgnoreCase))
                          ?? filas.FirstOrDefault();
            if (elegida != null) lista.SelectedItem = elegida; else MostrarFormulario(null);
        }

        private static string AcortarUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return string.Empty;
            var partes = url.TrimEnd('/').Split('/');
            return partes.Length >= 2 ? "…/" + partes[partes.Length - 1] : url;
        }

        private void Lista_SelectionChanged(object sender, SelectionChangedEventArgs e)
            => MostrarFormulario((lista.SelectedItem as Fila)?.Entidad);

        private void MostrarFormulario(ConfiguracionSistema c)
        {
            Ayudas.Limpiar(barra);
            _pasos.Clear();
            if (c == null)
            {
                formulario.Visibility = Visibility.Collapsed;
                placeholder.Visibility = Visibility.Visible;
                txtCodigo.Text = txtNombre.Text = txtRepo.Text = txtCarpeta.Text = string.Empty;
                return;
            }

            placeholder.Visibility = Visibility.Collapsed;
            formulario.Visibility = Visibility.Visible;
            txtCodigo.Text = c.Sistema.Codigo;
            txtNombre.Text = c.Sistema.Nombre;
            txtRepo.Text = c.RepositorioUrl;
            txtCarpeta.Text = c.CarpetaPrecompilada;
            foreach (var p in c.SecuenciaDeBuild.Pasos)
                _pasos.Add(new PasoDeBuildEditable { Orden = p.Orden, CarpetaProyecto = p.CarpetaProyecto, ParametrosMsBuild = p.ParametrosMsBuild });
        }

        private void Nuevo_Click(object sender, RoutedEventArgs e)
        {
            lista.SelectedItem = null;
            placeholder.Visibility = Visibility.Collapsed;
            formulario.Visibility = Visibility.Visible;
            Ayudas.Limpiar(barra);
            txtCodigo.Text = txtNombre.Text = txtRepo.Text = txtCarpeta.Text = string.Empty;
            _pasos.Clear();
            txtCodigo.Focus();
        }

        private void AgregarPaso_Click(object sender, RoutedEventArgs e)
        {
            var nuevo = new PasoDeBuildEditable { Orden = _pasos.Count + 1 };
            _pasos.Add(nuevo);
            gridPasos.SelectedItem = nuevo;
            gridPasos.ScrollIntoView(nuevo);
        }

        private void QuitarPaso_Click(object sender, RoutedEventArgs e)
        {
            gridPasos.CommitEdit(DataGridEditingUnit.Row, true);
            if (gridPasos.SelectedItem is PasoDeBuildEditable p) _pasos.Remove(p);
        }

        private void Guardar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            gridPasos.CommitEdit(DataGridEditingUnit.Row, true);

            var codigo = txtCodigo.Text.Trim().ToUpperInvariant();
            if (codigo.Length == 0) { Ayudas.Mostrar(barra, "El código de sistema es obligatorio."); return; }

            var repo = txtRepo.Text.Trim();
            if (repo.Length == 0) { Ayudas.Mostrar(barra, "La URL del repositorio es obligatoria."); return; }

            var carpeta = txtCarpeta.Text.Trim();
            if (carpeta.Length == 0) { Ayudas.Mostrar(barra, "La carpeta precompilada es obligatoria."); return; }

            var validos = _pasos.Where(p => !string.IsNullOrWhiteSpace(p.CarpetaProyecto)).ToList();
            if (validos.Count == 0) { Ayudas.Mostrar(barra, "Agrega al menos un paso de build con carpeta de proyecto."); return; }

            ConfiguracionSistema nueva;
            try
            {
                var nombre = string.IsNullOrWhiteSpace(txtNombre.Text) ? codigo : txtNombre.Text.Trim();
                var sistema = new Sistema(codigo, nombre);
                var pasos = validos.Select(p => new PasoDeBuild(p.Orden, p.CarpetaProyecto.Trim(), p.ParametrosMsBuild));
                nueva = new ConfiguracionSistema(sistema, repo, carpeta, new SecuenciaDeBuild(sistema, pasos));
            }
            catch (ArgumentException ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
                return;
            }

            var actualizada = _actuales
                .Where(c => !string.Equals(c.Sistema.Codigo, nueva.Sistema.Codigo, StringComparison.OrdinalIgnoreCase))
                .Append(nueva).ToList();

            var resultado = _bootstrapper.Sistemas.Guardar(actualizada);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar(codigo);
            Ayudas.Exito(barra, $"Sistema '{codigo}' guardado correctamente.");
        }

        private async void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            if (!(lista.SelectedItem is Fila fila))
            {
                Ayudas.Mostrar(barra, "Selecciona un sistema de la lista para eliminar.", InfoBarSeverity.Warning);
                return;
            }

            if (!await Ayudas.ConfirmarAsync("Eliminar sistema",
                    $"¿Eliminar la configuración de '{fila.Codigo}'?\nLos ambientes que lo referencian no podrán desplegarlo."))
                return;

            var actualizada = _actuales
                .Where(c => !string.Equals(c.Sistema.Codigo, fila.Codigo, StringComparison.OrdinalIgnoreCase)).ToList();
            var resultado = _bootstrapper.Sistemas.Guardar(actualizada);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar();
        }
    }
}
