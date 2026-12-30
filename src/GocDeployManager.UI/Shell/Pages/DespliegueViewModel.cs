using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GocDeployManager.Application.Auth;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Common;
using GocDeployManager.Domain.Entities;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages
{
    public sealed class LogItem
    {
        public string Hora { get; init; }
        public string Mensaje { get; init; }
        public Brush Texto { get; init; }
        public bool TieneColor => Texto != null;
        public Brush Fondo { get; init; }
        public FontWeight Peso { get; init; }
        public bool EsEncabezado { get; init; }
        public NivelMensajeSalida Nivel { get; init; }
    }

    /// <summary>Estado de un sistema durante el despliegue, tal como se muestra en su indicador.</summary>
    public sealed partial class EstadoSistemaItem : ObservableObject
    {
        public EstadoSistemaItem(Sistema sistema) { Sistema = sistema; }
        public Sistema Sistema { get; }
        public string Nombre => Sistema.Nombre;

        [ObservableProperty] private string _icono = "\u25CB";
        [ObservableProperty] private string _texto = "Pendiente";
        [ObservableProperty] private Brush _color;
        [ObservableProperty] private bool _esFinal;
    }

    public sealed partial class SistemaSeleccion : ObservableObject
    {
        public SistemaSeleccion(Sistema sistema) { Sistema = sistema; }
        public Sistema Sistema { get; }
        public string Nombre => Sistema.Nombre;

        [ObservableProperty] private bool _seleccionado = true;
        [ObservableProperty] private string _carpetaLocal = string.Empty;

        /// <summary>Qué hay hoy desplegado en este sistema en el ambiente elegido (según el historial).</summary>
        [ObservableProperty] private string _estadoActual = "Consultando el historial...";
        [ObservableProperty] private bool _hayAdvertencia;
    }

    /// <summary>Qué ícono acompaña al texto sobre la barra de progreso.</summary>
    public enum EstadoEtapa
    {
        Listo,
        EnCurso,
        Exitoso,
        Fallido,
    }

    public sealed partial class DespliegueViewModel : ObservableObject
    {
        private const int TipoGoc = 0;
        private const int TipoRamaEstandar = 1;
        private const int TipoOtraRama = 2;
        private const int TipoCarpetaLocal = 3;

        // Colores tomados del tema vigente al emitir cada mensaje (claro/oscuro); el respaldo solo
        // se usa si el recurso no existe.
        private static Brush Exito => Recurso("SystemFillColorSuccessBrush", 0x3F, 0xB9, 0x50);
        private static Brush Peligro => Recurso("SystemFillColorCriticalBrush", 0xF8, 0x51, 0x49);
        private static Brush Advertencia => Recurso("SystemFillColorCautionBrush", 0xD2, 0x99, 0x22);
        private static Brush Debug => Recurso("TextFillColorSecondaryBrush", 0x8B, 0x94, 0x9E);
        private static Brush Etapa => Recurso("AccentFillColorDefaultBrush", 0x1F, 0x6F, 0xEB);
        // Texto legible sobre los fondos de color anteriores (oscuro en tema oscuro, claro en tema claro).
        private static Brush Blanco => Recurso("TextOnAccentFillColorPrimaryBrush", 0xFF, 0xFF, 0xFF);
        private static readonly Brush Transparente = Brushes.Transparent;

        private static Brush Recurso(string clave, byte r, byte g, byte b)
            => System.Windows.Application.Current?.TryFindResource(clave) as Brush ?? Congelar(r, g, b);

        private readonly Bootstrapper _bootstrapper;
        private readonly SesionUsuario _sesion;
        private readonly Stopwatch _cronometro = new Stopwatch();
        private readonly DispatcherTimer _reloj;
        private readonly Dictionary<string, string> _carpetas = CarpetasLocales.Leer();
        private int _totalEtapas;
        private int _etapaActual;

        public DespliegueViewModel(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            _bootstrapper = bootstrapper;
            _sesion = sesion;
            LogVista = CollectionViewSource.GetDefaultView(Log);
            LogVista.Filter = CoincideConFiltro;
            Log.CollectionChanged += (s, e) => { if (HayFiltro) ActualizarResumenFiltro(); };
            _reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _reloj.Tick += (s, e) => Tiempo = _cronometro.Elapsed.ToString(@"hh\:mm\:ss");
            Recargar();
        }

        /// <summary>La vista la asigna: muestra el resumen y devuelve true si el operador confirma.</summary>
        public Func<ResumenDespliegue, bool> ConfirmarCritico { get; set; }

        /// <summary>La vista la asigna: avisa al operador de que terminó (true = con éxito). Solo se llama si está habilitado en la configuración.</summary>
        public Action<bool> AvisarFin { get; set; }

        public string[] Tipos { get; } = { "GOC", "Rama estándar", "Otra rama", "Carpeta local" };
        public ObservableCollection<string> Ramas { get; } = new ObservableCollection<string>();
        public ObservableCollection<Ambiente> Ambientes { get; } = new ObservableCollection<Ambiente>();
        public ObservableCollection<SistemaSeleccion> Sistemas { get; } = new ObservableCollection<SistemaSeleccion>();
        public ObservableCollection<LogItem> Log { get; } = new ObservableCollection<LogItem>();
        public ObservableCollection<EstadoSistemaItem> EstadosSistemas { get; } = new ObservableCollection<EstadoSistemaItem>();
        public bool HayEstados => EstadosSistemas.Count > 0;

        /// <summary>Vista filtrada del registro (búsqueda, nivel y detalle).</summary>
        public ICollectionView LogVista { get; }

        [ObservableProperty] private string _filtroTexto = string.Empty;
        [ObservableProperty] private bool _soloProblemas;
        [ObservableProperty] private bool _ocultarDetalle;
        [ObservableProperty] private string _resumenFiltro = string.Empty;

        partial void OnFiltroTextoChanged(string value) => AplicarFiltro();
        partial void OnSoloProblemasChanged(bool value) => AplicarFiltro();
        partial void OnOcultarDetalleChanged(bool value) => AplicarFiltro();

        public bool HayFiltro => !string.IsNullOrWhiteSpace(FiltroTexto) || SoloProblemas || OcultarDetalle;

        private bool CoincideConFiltro(object objeto)
        {
            var item = (LogItem)objeto;
            if (OcultarDetalle && item.Nivel == NivelMensajeSalida.Debug) return false;
            if (SoloProblemas && item.Nivel != NivelMensajeSalida.Warning && item.Nivel != NivelMensajeSalida.Error) return false;
            var texto = FiltroTexto?.Trim();
            return string.IsNullOrEmpty(texto) || item.Mensaje.IndexOf(texto, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void AplicarFiltro()
        {
            LogVista.Refresh();
            ActualizarResumenFiltro();
        }

        private void ActualizarResumenFiltro()
        {
            if (!HayFiltro) { ResumenFiltro = string.Empty; return; }
            var visibles = LogVista.Cast<object>().Count();
            ResumenFiltro = $"{visibles} de {Log.Count} líneas";
        }

        [RelayCommand]
        private void LimpiarFiltro()
        {
            FiltroTexto = string.Empty;
            SoloProblemas = false;
            OcultarDetalle = false;
        }

        /// <summary>Filtra el registro por las líneas de un sistema (todas llevan su nombre entre corchetes); repetir quita el filtro.</summary>
        [RelayCommand]
        private void FiltrarSistema(EstadoSistemaItem item)
        {
            if (item == null) return;
            var clave = $"[{item.Nombre}]";
            FiltroTexto = FiltroTexto == clave ? string.Empty : clave;
        }

        /// <summary>El texto de las líneas que se ven con el filtro actual, listo para pegar.</summary>
        public string TextoVisible() => string.Join(Environment.NewLine,
            LogVista.Cast<LogItem>().Select(i => string.IsNullOrEmpty(i.Hora) ? i.Mensaje : i.Hora + "  " + i.Mensaje));

        private void IniciarEstados(IEnumerable<Sistema> sistemas)
        {
            EstadosSistemas.Clear();
            foreach (var s in sistemas)
            {
                var item = new EstadoSistemaItem(s);
                Aplicar(item, EstadoSistemaDespliegue.Pendiente);
                EstadosSistemas.Add(item);
            }
            OnPropertyChanged(nameof(HayEstados));
        }

        private void AplicarEstado(string codigo, EstadoSistemaDespliegue estado)
        {
            var item = EstadosSistemas.FirstOrDefault(e => e.Sistema.Codigo == codigo);
            if (item != null) Aplicar(item, estado);
        }

        private static void Aplicar(EstadoSistemaItem item, EstadoSistemaDespliegue estado)
        {
            switch (estado)
            {
                case EstadoSistemaDespliegue.Validando: Poner(item, "\u25D4", "Validando...", Etapa, false); break;
                case EstadoSistemaDespliegue.Clonando: Poner(item, "\u25D4", "Clonando...", Etapa, false); break;
                case EstadoSistemaDespliegue.Compilando: Poner(item, "\u25D4", "Compilando...", Etapa, false); break;
                case EstadoSistemaDespliegue.Preparado: Poner(item, "\u25D1", "Listo para copiar", Etapa, false); break;
                case EstadoSistemaDespliegue.Respaldando: Poner(item, "\u25D4", "Respaldando...", Etapa, false); break;
                case EstadoSistemaDespliegue.Copiando: Poner(item, "\u25D5", "Copiando...", Etapa, false); break;
                case EstadoSistemaDespliegue.Desplegado: Poner(item, "\u2714", "Desplegado", Exito, true); break;
                case EstadoSistemaDespliegue.Fallido: Poner(item, "\u2716", "Falló", Peligro, true); break;
                case EstadoSistemaDespliegue.Revertido: Poner(item, "\u21B6", "Revertido", Advertencia, true); break;
                case EstadoSistemaDespliegue.SinRevertir: Poner(item, "\u26A0", "Sin revertir: revisar", Peligro, true); break;
                default: Poner(item, "\u25CB", "Pendiente", Debug, false); break;
            }
        }

        private static void Poner(EstadoSistemaItem item, string icono, string texto, Brush color, bool final)
        {
            item.Icono = icono;
            item.Texto = texto;
            item.Color = color;
            item.EsFinal = final;
        }

        /// <summary>Al terminar con error, lo que no llegó a tocarse se marca como «Sin cambios» (no quedó a medias).</summary>
        private void CerrarEstadosTrasFallo()
        {
            foreach (var item in EstadosSistemas.Where(e => !e.EsFinal))
                Poner(item, "\u25CB", "Sin cambios", Debug, true);
        }


        public bool UsaTexto => TipoIndex == TipoGoc || TipoIndex == TipoOtraRama;
        public bool UsaCarpetaLocal => TipoIndex == TipoCarpetaLocal;
        public bool UsaListaRamas => TipoIndex == TipoRamaEstandar;
        public string Sugerencia => TipoIndex == TipoOtraRama ? "feature/mi-rama" : "GOC-00000";
        public bool PuedeDesplegarUsuario => _sesion.Usuario.PuedeDesplegar;
        public bool NoEstaDesplegando => !EstaDesplegando;
        public bool HayError => !string.IsNullOrEmpty(MensajeError);
        public string TextoBoton => !PuedeDesplegarUsuario ? "Sin permiso para desplegar"
            : EsAmbienteCritico ? $"Iniciar despliegue en {AmbienteSeleccionado.Nombre.ToUpperInvariant()}" : "Iniciar despliegue";

        /// <summary>El ambiente elegido está marcado como crítico (p. ej. Producción): se avisa de forma permanente, no solo al confirmar.</summary>
        public bool EsAmbienteCritico => AmbienteSeleccionado != null && _bootstrapper.AmbientesCriticos.EsCritico(AmbienteSeleccionado.Nombre);
        public string AvisoCritico => EsAmbienteCritico
            ? $"{AmbienteSeleccionado.Nombre} es un ambiente crítico. Revisa el origen y los sistemas: antes de desplegar se te pedirá confirmar."
            : string.Empty;
        public Wpf.Ui.Controls.ControlAppearance AparienciaBoton => EsAmbienteCritico ? Wpf.Ui.Controls.ControlAppearance.Danger : Wpf.Ui.Controls.ControlAppearance.Primary;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(UsaTexto), nameof(UsaListaRamas), nameof(UsaCarpetaLocal), nameof(Sugerencia))]
        private int _tipoIndex = TipoGoc;

        [ObservableProperty] private string _textoReferencia = string.Empty;
        [ObservableProperty] private string _ramaSeleccionada;
        [ObservableProperty] private Ambiente _ambienteSeleccionado;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(NoEstaDesplegando))]
        [NotifyCanExecuteChangedFor(nameof(IniciarCommand))]
        private bool _estaDesplegando;

        [ObservableProperty] private double _progreso;
        [ObservableProperty] private string _etapaTexto = "Listo para desplegar.";
        [ObservableProperty] private EstadoEtapa _estado = EstadoEtapa.Listo;
        [ObservableProperty] private string _tiempo = "00:00:00";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HayError))]
        private string _mensajeError = string.Empty;
        [ObservableProperty] private string _mensajeResultado = string.Empty;
        [ObservableProperty] private InfoBarSeverity _severidadResultado = InfoBarSeverity.Informational;
        [ObservableProperty] private bool _hayResultado;

        partial void OnTipoIndexChanged(int value)
        {
            TextoReferencia = string.Empty;
            MensajeError = string.Empty;
        }

        partial void OnAmbienteSeleccionadoChanged(Ambiente value)
        {
            OnPropertyChanged(nameof(EsAmbienteCritico));
            OnPropertyChanged(nameof(AvisoCritico));
            OnPropertyChanged(nameof(TextoBoton));
            OnPropertyChanged(nameof(AparienciaBoton));
            Sistemas.Clear();
            if (value == null) return;
            foreach (var item in value.Sistemas)
            {
                var seleccion = new SistemaSeleccion(item.Sistema);
                if (_carpetas.TryGetValue(item.Sistema.Codigo, out var carpeta))
                    seleccion.CarpetaLocal = carpeta;
                // Se conserva lo escrito aunque la pantalla se recargue o cambie el ambiente.
                seleccion.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(SistemaSeleccion.CarpetaLocal))
                        _carpetas[seleccion.Sistema.Codigo] = seleccion.CarpetaLocal;
                };
                Sistemas.Add(seleccion);
            }

            _ = CargarEstadosActualesAsync(value);
        }

        /// <summary>
        /// Consulta el historial (fuera del hilo de la interfaz) y muestra junto a cada sistema qué hay hoy desplegado.
        /// Si el operador cambió de ambiente mientras tanto, el resultado se descarta.
        /// </summary>
        private async Task CargarEstadosActualesAsync(Ambiente ambiente)
        {
            if (ambiente == null) return;
            var codigos = ambiente.Sistemas.Select(s => s.Sistema.Codigo).ToList();

            try
            {
                var estados = await Task.Run(() => _bootstrapper.Historial.EstadoActual(ambiente.Nombre, codigos));
                if (!ReferenceEquals(ambiente, AmbienteSeleccionado)) return;

                foreach (var s in Sistemas)
                {
                    if (!estados.TryGetValue(s.Sistema.Codigo, out var estado)) continue;
                    s.EstadoActual = estado.Descripcion();
                    s.HayAdvertencia = estado.FalloPosterior != null;
                }
            }
            catch (Exception)
            {
                // El estado actual es informativo: si el historial no responde, el despliegue sigue siendo posible.
                if (!ReferenceEquals(ambiente, AmbienteSeleccionado)) return;
                foreach (var s in Sistemas)
                {
                    s.EstadoActual = "No se pudo consultar el historial";
                    s.HayAdvertencia = false;
                }
            }
        }

        /// <summary>Recarga ambientes y ramas (p. ej. tras editar la configuración).</summary>
        public void Recargar()
        {
            if (EstaDesplegando) return;

            try
            {
                var actual = AmbienteSeleccionado?.Nombre;
                Ambientes.Clear();
                foreach (var a in _bootstrapper.Ambientes.ObtenerTodos())
                    Ambientes.Add(a);
                AmbienteSeleccionado = Ambientes.FirstOrDefault(a => a.Nombre == actual) ?? Ambientes.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MensajeError = $"No se pudieron cargar los ambientes: {ex.Message}";
            }

            try
            {
                var actual = RamaSeleccionada;
                Ramas.Clear();
                foreach (var r in _bootstrapper.Ramas.ObtenerTodas())
                    Ramas.Add(r);
                RamaSeleccionada = Ramas.Contains(actual) ? actual : Ramas.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MensajeError = $"No se pudieron cargar las ramas estándar: {ex.Message}";
            }
        }

        [RelayCommand]
        private void SeleccionarTodos(string valor)
        {
            // El CommandParameter de XAML llega como texto ("True"/"False").
            var marcar = bool.Parse(valor);
            foreach (var s in Sistemas) s.Seleccionado = marcar;
        }

        private bool PuedeIniciar() => !EstaDesplegando && PuedeDesplegarUsuario;

        [RelayCommand(CanExecute = nameof(PuedeIniciar))]
        private async Task IniciarAsync()
        {
            MensajeError = string.Empty;
            HayResultado = false;

            var esLocal = UsaCarpetaLocal;
            Result<ReferenciaDespliegue> referencia = null;
            if (!esLocal)
            {
                referencia = ObtenerReferencia();
                if (referencia.IsFailure) { MensajeError = referencia.Error; return; }
            }

            if (AmbienteSeleccionado == null) { MensajeError = "Selecciona un ambiente."; return; }

            var seleccionados = Sistemas.Where(s => s.Seleccionado).Select(s => s.Sistema).ToList();
            if (seleccionados.Count == 0) { MensajeError = "Selecciona al menos un sistema."; return; }

            SolicitudDespliegue solicitud;
            if (esLocal)
            {
                var sinCarpeta = Sistemas.FirstOrDefault(s => s.Seleccionado && string.IsNullOrWhiteSpace(s.CarpetaLocal));
                if (sinCarpeta != null) { MensajeError = $"Indica la carpeta local de {sinCarpeta.Nombre}."; return; }

                CarpetasLocales.Guardar(_carpetas);
                solicitud = new SolicitudDespliegue(
                    AmbienteSeleccionado, seleccionados, _carpetas,
                    _sesion.Usuario.NombreUsuario, Environment.UserName, Environment.MachineName);
            }
            else
            {
                if (string.IsNullOrEmpty(_sesion.Usuario.UsuarioBitbucket) ||
                    string.IsNullOrEmpty(_sesion.ContrasenaBitbucketEnClaro))
                {
                    MensajeError = "Tu usuario no tiene credenciales de Bitbucket configuradas.";
                    return;
                }

                solicitud = new SolicitudDespliegue(
                    referencia.Value, AmbienteSeleccionado, seleccionados,
                    _sesion.Usuario.NombreUsuario, Environment.UserName, Environment.MachineName,
                    _sesion.Usuario.UsuarioBitbucket, _sesion.ContrasenaBitbucketEnClaro,
                    _bootstrapper.RutaClonado);
            }

            // Ambiente crítico (Producción...): el operador debe confirmar explícitamente. Sin ventana de confirmación no se despliega.
            if (_bootstrapper.AmbientesCriticos.EsCritico(AmbienteSeleccionado.Nombre))
            {
                var resumen = new ResumenDespliegue
                {
                    Ambiente = AmbienteSeleccionado.Nombre,
                    EsCarpetaLocal = esLocal,
                    Origen = esLocal ? "Carpeta local (sin git)" : $"{solicitud.Referencia.Etiqueta} · rama {solicitud.Referencia.Rama}",
                    Sistemas = seleccionados
                        .Select(s => (s.Nombre, AmbienteSeleccionado.BuscarSistema(s)?.RutaDestino ?? "(sin ruta configurada)"))
                        .ToList(),
                };

                if (ConfirmarCritico == null || !ConfirmarCritico(resumen))
                {
                    MensajeError = "Despliegue cancelado: no se confirmó el despliegue en " + AmbienteSeleccionado.Nombre + ".";
                    return;
                }
            }

            // Por sistema: Validación, Clonado (no en carpeta local), Compilación y Despliegue; + 1 de finalización.
            _totalEtapas = seleccionados.Count * (esLocal ? 3 : 4) + 1;
            _etapaActual = 0;
            Log.Clear();
            IniciarEstados(seleccionados);
            Progreso = 0;
            Tiempo = "00:00:00";
            MostrarEtapa("Iniciando...", EstadoEtapa.EnCurso);
            EstaDesplegando = true;
            _cronometro.Restart();
            _reloj.Start();

            // Progress<T> se crea en el hilo de UI: los reportes llegan ya marshalleados.
            var progreso = new Progress<MensajeSalidaDespliegue>(MostrarMensaje);
            var resultado = await Task.Run(() => _bootstrapper.Orquestador.EjecutarDespliegue(solicitud, progreso));

            _reloj.Stop();
            Tiempo = _cronometro.Elapsed.ToString(@"hh\:mm\:ss");
            EstaDesplegando = false;
            HayResultado = true;
            _ = CargarEstadosActualesAsync(AmbienteSeleccionado);
            if (_bootstrapper.AvisarAlTerminar)
                AvisarFin?.Invoke(resultado.IsSuccess);

            if (resultado.IsSuccess)
            {
                Progreso = 100;
                MostrarEtapa("Despliegue exitoso.", EstadoEtapa.Exitoso);
                SeveridadResultado = InfoBarSeverity.Success;
                MensajeResultado = $"{solicitud.Referencia.Etiqueta} desplegado en {solicitud.Ambiente.Nombre} correctamente.";
            }
            else
            {
                MostrarEtapa("Despliegue fallido.", EstadoEtapa.Fallido);
                CerrarEstadosTrasFallo();
                SeveridadResultado = InfoBarSeverity.Error;
                MensajeResultado = PrimeraLinea(resultado.Error);
            }
        }

        private Result<ReferenciaDespliegue> ObtenerReferencia()
        {
            switch (TipoIndex)
            {
                case TipoRamaEstandar:
                    return string.IsNullOrEmpty(RamaSeleccionada)
                        ? Result.Fail<ReferenciaDespliegue>("No hay una rama estándar seleccionada (el administrador las configura en Configuración › Ramas).")
                        : ReferenciaDespliegue.DesdeRama(RamaSeleccionada);
                case TipoOtraRama:
                    return ReferenciaDespliegue.DesdeRama(TextoReferencia);
                default:
                    var goc = Goc.Crear(TextoReferencia);
                    return goc.IsFailure
                        ? Result.Fail<ReferenciaDespliegue>(goc.Error)
                        : Result.Ok(ReferenciaDespliegue.DesdeGoc(goc.Value));
            }
        }

        private void MostrarMensaje(MensajeSalidaDespliegue mensaje)
        {
            if (mensaje.EstadoSistema.HasValue)
            {
                AplicarEstado(mensaje.SistemaCodigo, mensaje.EstadoSistema.Value);
                return;
            }

            if (mensaje.Etapa.HasValue)
            {
                _etapaActual++;
                Progreso = Math.Min(100, _etapaActual * 100.0 / _totalEtapas);

                var fondo = mensaje.Nivel == NivelMensajeSalida.Success ? Exito
                          : mensaje.Nivel == NivelMensajeSalida.Error ? Peligro
                          : Etapa;
                Log.Add(new LogItem
                {
                    Hora = string.Empty, Mensaje = mensaje.Texto, Texto = Blanco, Fondo = fondo,
                    Peso = FontWeights.SemiBold, EsEncabezado = true, Nivel = mensaje.Nivel,
                });
            }
            else
            {
                var formato = mensaje.Nivel == NivelMensajeSalida.Debug ? "HH:mm:ss.fff" : "HH:mm:ss";
                Log.Add(new LogItem
                {
                    Hora = mensaje.Momento.ToString(formato),
                    Mensaje = Prefijo(mensaje.Nivel) + mensaje.Texto,
                    Texto = ColorPara(mensaje.Nivel), Fondo = Transparente, Peso = FontWeights.Normal, Nivel = mensaje.Nivel,
                });
            }

            if (mensaje.EsResumen)
                MostrarEtapa(mensaje.Texto, EstadoEtapa.EnCurso);
        }

        private void MostrarEtapa(string texto, EstadoEtapa estado)
        {
            EtapaTexto = texto;
            Estado = estado;
        }

        private static Brush ColorPara(NivelMensajeSalida nivel)
        {
            switch (nivel)
            {
                case NivelMensajeSalida.Success: return Exito;
                case NivelMensajeSalida.Warning: return Advertencia;
                case NivelMensajeSalida.Error: return Peligro;
                case NivelMensajeSalida.Debug: return Debug;
                default: return null; // hereda el color del tema
            }
        }

        private static string Prefijo(NivelMensajeSalida nivel)
        {
            switch (nivel)
            {
                case NivelMensajeSalida.Success: return "[SUCCESS] ";
                case NivelMensajeSalida.Warning: return "[WARNING] ";
                case NivelMensajeSalida.Error: return "[ERROR] ";
                default: return string.Empty;
            }
        }

        private static string PrimeraLinea(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            var i = texto.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? texto : texto.Substring(0, i);
        }

        private static Brush Congelar(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
