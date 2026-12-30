using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Application.Auth;
using GocDeployManager.Domain.Entities;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages
{
    public partial class RespaldosWindow : FluentWindow
    {
        private const string Todos = "Todos";

        private sealed class Fila
        {
            public string Fecha { get; set; }
            public string Ambiente { get; set; }
            public string Sistema { get; set; }
            public string Antes { get; set; }
            public string Usuario { get; set; }
            public int Archivos { get; set; }
            public string Tamano { get; set; }
            public Respaldo Entidad { get; set; }
        }

        private readonly Bootstrapper _bootstrapper;
        private readonly SesionUsuario _sesion;
        private bool _restaurando;
        private bool _cargando;

        /// <param name="ambiente">Filtro inicial opcional (p. ej. el del despliegue seleccionado en el Historial).</param>
        public RespaldosWindow(Bootstrapper bootstrapper, SesionUsuario sesion, string ambiente = null, string sistema = null)
        {
            _bootstrapper = bootstrapper;
            _sesion = sesion;
            InitializeComponent();
            Loaded += (s, e) => GocDeployManager.UI.Tema.TemaManager.Registrar(this);

            _cargando = true;
            try
            {
                var todos = _bootstrapper.Respaldos.Listar();
                Rellenar(comboAmbiente, todos.Select(r => r.Ambiente), ambiente);
                Rellenar(comboSistema, todos.Select(r => r.SistemaCodigo), sistema);
            }
            catch (Exception ex)
            {
                Aviso(InfoBarSeverity.Error, "No se pudieron leer los respaldos", ex.Message);
            }
            _cargando = false;

            Cargar();
        }

        private static void Rellenar(ComboBox combo, IEnumerable<string> valores, string elegido)
        {
            var lista = new List<string> { Todos };
            lista.AddRange(valores.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v));
            combo.ItemsSource = lista;
            combo.SelectedItem = lista.FirstOrDefault(v => string.Equals(v, elegido, StringComparison.OrdinalIgnoreCase)) ?? Todos;
        }

        private static string Elegido(ComboBox combo) =>
            combo.SelectedItem is string s && s != Todos ? s : null;

        private void Cargar()
        {
            try
            {
                var filas = _bootstrapper.Respaldos.Listar(Elegido(comboAmbiente), Elegido(comboSistema))
                    .Select(r => new Fila
                    {
                        Fecha = r.FechaHora.ToString("dd/MM/yyyy HH:mm:ss"),
                        Ambiente = r.Ambiente,
                        Sistema = r.SistemaCodigo,
                        Antes = string.IsNullOrWhiteSpace(r.Referencia) ? "—" : r.Referencia,
                        Usuario = r.UsuarioAplicacion,
                        Archivos = r.Archivos,
                        Tamano = Formato(r.Bytes),
                        Entidad = r,
                    }).ToList();

                grid.ItemsSource = filas;
                lblVacio.Visibility = filas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                Aviso(InfoBarSeverity.Error, "No se pudieron leer los respaldos", ex.Message);
            }
            ActualizarBotones();
        }

        private Respaldo Seleccionado => (grid.SelectedItem as Fila)?.Entidad;

        private void ActualizarBotones()
        {
            var r = Seleccionado;
            btnRestaurar.IsEnabled = r != null && !_restaurando && _sesion.Usuario.PuedeDesplegar;
            btnAbrir.IsEnabled = r != null && File.Exists(r.RutaArchivo);
            lblDetalle.Text = r == null
                ? (_sesion.Usuario.PuedeDesplegar ? "Selecciona un respaldo para restaurarlo." : "Tu rol no permite restaurar respaldos; solo consultarlos.")
                : $"Se restaurará en: {r.RutaDestino}";
        }

        private void Filtro_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_cargando && IsLoaded) Cargar();
        }

        private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => ActualizarBotones();

        private void Abrir_Click(object sender, RoutedEventArgs e)
        {
            var r = Seleccionado;
            if (r == null) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{r.RutaArchivo}\"") { UseShellExecute = true }); }
            catch (Exception ex) { Aviso(InfoBarSeverity.Warning, "No se pudo abrir la carpeta", ex.Message); }
        }

        private async void Restaurar_Click(object sender, RoutedEventArgs e)
        {
            var respaldo = Seleccionado;
            if (respaldo == null || _restaurando) return;

            // En un ambiente crítico (Producción...) revertir exige lo mismo que desplegar: escribir el nombre del ambiente.
            if (_bootstrapper.AmbientesCriticos.EsCritico(respaldo.Ambiente))
            {
                var resumen = new ResumenDespliegue
                {
                    Verbo = "Revertir",
                    Ambiente = respaldo.Ambiente,
                    Origen = $"Respaldo del {respaldo.FechaHora:dd/MM/yyyy HH:mm:ss} (estado anterior a " +
                             $"{(string.IsNullOrWhiteSpace(respaldo.Referencia) ? "un despliegue" : respaldo.Referencia)}). " +
                             "Antes de restaurar se guarda el estado actual.",
                    Sistemas = new[] { (respaldo.SistemaCodigo, respaldo.RutaDestino) },
                };
                if (new ConfirmarCriticoWindow(resumen) { Owner = this }.ShowDialog() != true) return;
            }
            else
            {
                var confirmar = System.Windows.MessageBox.Show(this,
                    $"Se reemplazará el contenido de:\n{respaldo.RutaDestino}\n\n" +
                    $"por el respaldo del {respaldo.FechaHora:dd/MM/yyyy HH:mm:ss} ({respaldo.SistemaCodigo} en {respaldo.Ambiente}, " +
                    $"estado anterior a {(string.IsNullOrWhiteSpace(respaldo.Referencia) ? "un despliegue" : respaldo.Referencia)}).\n\n" +
                    "Antes de restaurar se guarda el estado actual, así que esta acción se puede deshacer.\n\n¿Continuar?",
                    "Confirmar reversión", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No);
                if (confirmar != System.Windows.MessageBoxResult.Yes) return;
            }

            _restaurando = true;
            barra.IsOpen = false;
            lblProgreso.Text = "Iniciando...";
            ActualizarBotones();
            comboAmbiente.IsEnabled = comboSistema.IsEnabled = false;

            var usuario = _sesion.Usuario.NombreUsuario;
            var progreso = new Progress<string>(t => lblProgreso.Text = t);
            var resultado = await Task.Run(() => _bootstrapper.Respaldos.Restaurar(
                respaldo, usuario, Environment.UserName, Environment.MachineName, t => ((IProgress<string>)progreso).Report(t)));

            _restaurando = false;
            comboAmbiente.IsEnabled = comboSistema.IsEnabled = true;
            lblProgreso.Text = string.Empty;

            if (resultado.IsSuccess)
                Aviso(InfoBarSeverity.Success, "Reversión completada",
                    $"{respaldo.SistemaCodigo} en {respaldo.Ambiente} quedó como antes de {respaldo.Referencia}. Quedó registrada en el Historial.");
            else
                Aviso(InfoBarSeverity.Error, "No se pudo revertir", FormatoError(resultado.Error));

            Cargar(); // aparece el respaldo del estado previo a la reversión
        }

        private void Aviso(InfoBarSeverity severidad, string titulo, string mensaje)
        {
            barra.Severity = severidad;
            barra.Title = titulo;
            barra.Message = mensaje;
            barra.IsOpen = true;
        }

        private static string FormatoError(string error)
        {
            if (string.IsNullOrEmpty(error)) return error;
            var i = error.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? error : error.Substring(0, i);
        }

        private static string Formato(long bytes) =>
            bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024.0):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";
    }
}
