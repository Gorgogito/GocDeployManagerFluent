using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Application.Exclusiones;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class ExclusionesTab : UserControl
    {
        private readonly Bootstrapper _bootstrapper;
        private readonly string _usuario;
        private readonly ObservableCollection<PatronEditable> _patrones = new ObservableCollection<PatronEditable>();

        public ExclusionesTab(Bootstrapper bootstrapper, string usuario)
        {
            _bootstrapper = bootstrapper;
            _usuario = usuario;
            InitializeComponent();
            grid.ItemsSource = _patrones;
            Cargar();
        }

        private void Cargar()
        {
            _patrones.Clear();
            try
            {
                foreach (var patron in _bootstrapper.Exclusiones.ObtenerTodas())
                    _patrones.Add(new PatronEditable { Patron = patron });
            }
            catch (Exception ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
            }
        }

        private void Agregar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            var nuevo = new PatronEditable();
            _patrones.Add(nuevo);
            grid.SelectedItem = nuevo;
            grid.ScrollIntoView(nuevo);
            grid.CurrentCell = new DataGridCellInfo(nuevo, grid.Columns[0]);
            grid.BeginEdit();
        }

        private void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (!(grid.SelectedItem is PatronEditable seleccionado))
            {
                Ayudas.Mostrar(barra, "Selecciona un patrón de la lista para eliminar.", Wpf.Ui.Controls.InfoBarSeverity.Warning);
                return;
            }
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            _patrones.Remove(seleccionado);
        }

        private void Descartar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            Cargar();
        }

        private async void Guardar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            grid.CommitEdit(DataGridEditingUnit.Row, true);

            var lista = _patrones.Select(p => p.Patron).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();

            // Quitar la protección del web.config es legítimo, pero afecta a todos los ambientes: se pide confirmar.
            if (!ReglasExclusionService.Protege(lista, ReglasExclusionService.ArchivoCritico))
            {
                var seguir = await Ayudas.ConfirmarAsync("Sin protección de web.config",
                    "La lista no protege el archivo web.config: cada despliegue lo sobrescribirá en todos los ambientes, con la configuración del repositorio.\n\n¿Guardar de todos modos?",
                    "Guardar");
                if (!seguir) return;
            }

            try
            {
                var resultado = _bootstrapper.Exclusiones.Guardar(lista, _usuario);
                if (resultado.IsFailure)
                {
                    Ayudas.Mostrar(barra, resultado.Error);
                    return;
                }
            }
            catch (Exception ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
                return;
            }

            Cargar();
            Ayudas.Exito(barra, "Reglas de exclusión guardadas. Rigen desde el próximo despliegue de cualquier operador.");
        }
    }
}
