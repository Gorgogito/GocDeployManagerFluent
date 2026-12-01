using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class RamasTab : UserControl
    {
        private readonly Bootstrapper _bootstrapper;
        private readonly ObservableCollection<RamaEditable> _ramas = new ObservableCollection<RamaEditable>();

        public RamasTab(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();
            grid.ItemsSource = _ramas;
            Cargar();
        }

        private void Cargar()
        {
            _ramas.Clear();
            try
            {
                foreach (var rama in _bootstrapper.Ramas.ObtenerTodas())
                    _ramas.Add(new RamaEditable { Nombre = rama });
            }
            catch (Exception ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
            }
        }

        private void Agregar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            var nueva = new RamaEditable();
            _ramas.Add(nueva);
            grid.SelectedItem = nueva;
            grid.ScrollIntoView(nueva);
            grid.CurrentCell = new DataGridCellInfo(nueva, grid.Columns[0]);
            grid.BeginEdit();
        }

        private void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (!(grid.SelectedItem is RamaEditable seleccionada))
            {
                Ayudas.Mostrar(barra, "Selecciona una rama de la lista para eliminar.", Wpf.Ui.Controls.InfoBarSeverity.Warning);
                return;
            }
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            _ramas.Remove(seleccionada);
        }

        private void Guardar_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            grid.CommitEdit(DataGridEditingUnit.Row, true);

            try
            {
                var resultado = _bootstrapper.Ramas.Guardar(_ramas.Select(r => r.Nombre).ToList());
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
            Ayudas.Exito(barra, "Ramas estándar guardadas correctamente.");
        }
    }
}
