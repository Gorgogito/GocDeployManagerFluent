using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GocDeployManager.Application.Auth;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages
{
    public partial class HistorialView : Page
    {
        private const string TodosAmbientes = "Todos";
        private const string TodosSistemas = "Todos";
        private const string CualquierResultado = "Todos";

        private sealed class Fila
        {
            public string Fecha { get; set; }
            public string Goc { get; set; }
            public string Ambiente { get; set; }
            public string Sistemas { get; set; }
            public string Resultado { get; set; }
            public bool EsExitoso { get; set; }
            public string Usuario { get; set; }
            public string Compilacion { get; set; }
            public string TiempoDespliegue { get; set; }
            public Despliegue Entidad { get; set; }
        }

        private readonly Bootstrapper _bootstrapper;
        private readonly SesionUsuario _sesion;
        private List<Despliegue> _resultados = new List<Despliegue>();

        public HistorialView(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            _bootstrapper = bootstrapper;
            _sesion = sesion;
            InitializeComponent();
            // Al entrar a la pantalla se refrescan opciones y resultados (hay despliegues y configuración nuevos).
            Loaded += (s, e) => { CargarOpciones(); Buscar(); };
        }

        private void CargarOpciones()
        {
            try
            {
                Rellenar(comboAmbiente, TodosAmbientes, _bootstrapper.Ambientes.ObtenerTodos().Select(a => a.Nombre));
                Rellenar(comboSistema, TodosSistemas, _bootstrapper.Sistemas.ObtenerTodos().Select(c => c.Sistema.Codigo));
                Rellenar(comboResultado, CualquierResultado,
                    new[] { ResultadoDespliegue.Exitoso.ToString(), ResultadoDespliegue.Fallido.ToString() });
            }
            catch (Exception ex)
            {
                Ayudas(ex.Message);
            }
        }

        private static void Rellenar(ComboBox combo, string primero, IEnumerable<string> opciones)
        {
            var actual = combo.SelectedItem as string;
            combo.ItemsSource = new[] { primero }.Concat(opciones).ToList();
            combo.SelectedItem = actual != null && ((IEnumerable<string>)combo.ItemsSource).Contains(actual) ? actual : primero;
        }

        private void Buscar()
        {
            Configuracion.Ayudas.Limpiar(barra);

            var filtro = new FiltroHistorial
            {
                Goc = string.IsNullOrWhiteSpace(txtGoc.Text) ? null : txtGoc.Text.Trim(),
                Ambiente = comboAmbiente.SelectedIndex <= 0 ? null : comboAmbiente.SelectedItem as string,
                Sistema = comboSistema.SelectedIndex <= 0 ? null : comboSistema.SelectedItem as string,
                Resultado = comboResultado.SelectedIndex <= 0
                    ? (ResultadoDespliegue?)null
                    : (ResultadoDespliegue)Enum.Parse(typeof(ResultadoDespliegue), (string)comboResultado.SelectedItem),
                FechaDesde = dpDesde.SelectedDate,
                FechaHasta = dpHasta.SelectedDate?.Date.AddDays(1).AddTicks(-1),
            };

            try
            {
                _resultados = _bootstrapper.Historial.Buscar(filtro).ToList();
            }
            catch (Exception ex)
            {
                _resultados = new List<Despliegue>();
                Ayudas($"No se pudo consultar el historial: {ex.Message}");
            }

            grid.ItemsSource = _resultados.Select(d => new Fila
            {
                Fecha = d.FechaHora.ToString("yyyy-MM-dd HH:mm"),
                Goc = d.Goc,
                Ambiente = d.Ambiente,
                Sistemas = string.Join(", ", d.Sistemas),
                Resultado = d.Resultado.ToString(),
                EsExitoso = d.Resultado == ResultadoDespliegue.Exitoso,
                Usuario = d.UsuarioAplicacion,
                Compilacion = d.TiempoCompilacion.ToString(@"hh\:mm\:ss"),
                TiempoDespliegue = d.TiempoDespliegue.ToString(@"hh\:mm\:ss"),
                Entidad = d,
            }).ToList();

            lblEstado.Text = $"{_resultados.Count} despliegue(s) encontrado(s).";
            MostrarDetalle(null);
        }

        private void Buscar_Click(object sender, RoutedEventArgs e) => Buscar();

        private void Respaldos_Click(object sender, RoutedEventArgs e)
        {
            // Si hay un despliegue seleccionado, la ventana abre filtrada por su ambiente (y sistema, si fue uno solo).
            var elegido = (grid.SelectedItem as Fila)?.Entidad;
            var sistema = elegido != null && elegido.Sistemas.Count == 1 ? elegido.Sistemas[0] : null;
            new RespaldosWindow(_bootstrapper, _sesion, elegido?.Ambiente, sistema) { Owner = Window.GetWindow(this) }.ShowDialog();
            Buscar(); // una reversión queda registrada en el historial
        }

        private void Filtro_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Buscar();
        }

        private void Limpiar_Click(object sender, RoutedEventArgs e)
        {
            txtGoc.Text = string.Empty;
            comboAmbiente.SelectedIndex = 0;
            comboSistema.SelectedIndex = 0;
            comboResultado.SelectedIndex = 0;
            dpDesde.SelectedDate = null;
            dpHasta.SelectedDate = null;
            Buscar();
        }

        // ─── Detalle ──────────────────────────────────────────────────────

        private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
            => MostrarDetalle((grid.SelectedItem as Fila)?.Entidad);

        private void MostrarDetalle(Despliegue d)
        {
            if (d == null)
            {
                panelDetalle.Visibility = Visibility.Collapsed;
                placeholderDetalle.Visibility = Visibility.Visible;
                return;
            }

            placeholderDetalle.Visibility = Visibility.Collapsed;
            panelDetalle.Visibility = Visibility.Visible;

            var exitoso = d.Resultado == ResultadoDespliegue.Exitoso;
            dGoc.Text = d.Goc;
            dResultado.Text = d.Resultado.ToString();
            // Referencias dinámicas: el color sigue al tema si se cambia con el detalle abierto.
            dResultado.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
                exitoso ? "SystemFillColorSuccessBrush" : "SystemFillColorCriticalBrush");
            dFecha.Text = d.FechaHora.ToString("yyyy-MM-dd HH:mm:ss");
            dRama.Text = d.Rama;
            dAmbiente.Text = d.Ambiente;
            dSistemas.Text = string.Join(", ", d.Sistemas);
            dUsuarioApp.Text = d.UsuarioAplicacion;
            dUsuarioWin.Text = $"{d.UsuarioWindows} @ {d.Equipo}";
            dTiempos.Text = $"Compilación {d.TiempoCompilacion:hh\\:mm\\:ss}  ·  Despliegue {d.TiempoDespliegue:hh\\:mm\\:ss}";
            dErrores.Text = string.IsNullOrEmpty(d.Errores) ? "(ninguno)" : d.Errores;
            dErrores.SetResourceReference(System.Windows.Controls.TextBox.ForegroundProperty,
                exitoso || string.IsNullOrEmpty(d.Errores) ? "TextFillColorPrimaryBrush" : "SystemFillColorCriticalBrush");
            dObservaciones.Text = string.IsNullOrEmpty(d.Observaciones) ? "(ninguna)" : d.Observaciones;
        }

        // ─── Exportación ──────────────────────────────────────────────────

        private void ExportarExcel_Click(object sender, RoutedEventArgs e)
            => Exportar("Excel (*.xlsx)|*.xlsx", "HistorialDespliegues.xlsx", "Excel", ExportadorHistorial.ExportarExcel);

        private void ExportarPdf_Click(object sender, RoutedEventArgs e)
            => Exportar("PDF (*.pdf)|*.pdf", "HistorialDespliegues.pdf", "PDF", ExportadorHistorial.ExportarPdf);

        private void Exportar(string filtro, string nombre, string formato, Action<IReadOnlyList<Despliegue>, string> exportar)
        {
            Configuracion.Ayudas.Limpiar(barra);
            if (_resultados.Count == 0)
            {
                Configuracion.Ayudas.Mostrar(barra, "No hay resultados para exportar.", InfoBarSeverity.Warning);
                return;
            }

            var dialogo = new SaveFileDialog { Filter = filtro, FileName = nombre };
            if (dialogo.ShowDialog(Window.GetWindow(this)) != true) return;

            try
            {
                exportar(_resultados, dialogo.FileName);
                Configuracion.Ayudas.Exito(barra, $"Se exportaron {_resultados.Count} registros a {formato}.");
            }
            catch (Exception ex)
            {
                Ayudas($"Error al exportar: {ex.Message}");
            }
        }

        private void Ayudas(string mensaje) => Configuracion.Ayudas.Mostrar(barra, mensaje);

        private static Brush Congelar(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
