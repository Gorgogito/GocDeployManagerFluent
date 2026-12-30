using System;
using System.Windows;
using GocDeployManager.Application.Auth;
using GocDeployManager.Domain.Entities;
using GocDeployManager.UI.Shell.Pages;
using GocDeployManager.UI.Tema;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell
{
    public partial class ShellWindow : FluentWindow
    {
        private readonly Bootstrapper _bootstrapper;
        private readonly SesionUsuario _sesion;

        public ShellWindow(Bootstrapper bootstrapper, SesionUsuario sesion)
        {
            _bootstrapper = bootstrapper;
            _sesion = sesion;
            InitializeComponent();

            navegacion.SetPageProviderService(new ProveedorDePaginas(CrearPagina));
            // La configuración es solo para administradores.
            itemConfiguracion.Visibility = sesion.Usuario.Rol == RolUsuario.Administrador
                ? Visibility.Visible
                : Visibility.Collapsed;

            Loaded += (s, e) =>
            {
                TemaManager.Registrar(this);
                ActualizarBotonTema();
                navegacion.Navigate(typeof(DespliegueView));
                if (_bootstrapper.BuscarActualizacionAlIniciar) _ = BuscarActualizacionAsync();
            };
        }

        private void Tema_Click(object sender, RoutedEventArgs e)
        {
            var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = btnTema, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Grupo(string titulo, System.Collections.Generic.IEnumerable<DefinicionTema> temas)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new System.Windows.Controls.Separator());
                if (titulo != null)
                    menu.Items.Add(new System.Windows.Controls.MenuItem { Header = titulo, IsEnabled = false, FontWeight = FontWeights.SemiBold });
                foreach (var tema in temas)
                {
                    var elegido = tema;
                    var item = new System.Windows.Controls.MenuItem
                    {
                        Header = tema.Nombre,
                        IsCheckable = true,
                        IsChecked = TemaManager.Actual.Id == tema.Id,
                        Icon = Muestra(tema),
                    };
                    item.Click += (s, a) => { TemaManager.Establecer(elegido.Id); ActualizarBotonTema(); };
                    menu.Items.Add(item);
                }
            }
            Grupo(null, CatalogoDeTemas.Predeterminados);
            Grupo("Oscuros", CatalogoDeTemas.Oscuros);
            Grupo("Claros", CatalogoDeTemas.Claros);
            menu.IsOpen = true;
        }

        /// <summary>Circulito con el fondo y el acento del tema, para reconocerlo en el menú.</summary>
        private static FrameworkElement Muestra(DefinicionTema tema)
        {
            var fondo = tema.Fondo ?? (tema.Base == Wpf.Ui.Appearance.ApplicationTheme.Light ? System.Windows.Media.Color.FromRgb(0xFA, 0xFA, 0xFA)
                                    : tema.Base == Wpf.Ui.Appearance.ApplicationTheme.Dark ? System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20)
                                    : System.Windows.Media.Color.FromRgb(0x80, 0x80, 0x80));
            var acento = tema.Acento ?? System.Windows.Media.Color.FromRgb(0x00, 0x78, 0xD4);
            return new System.Windows.Shapes.Ellipse
            {
                Width = 16, Height = 16,
                Fill = new System.Windows.Media.SolidColorBrush(fondo),
                Stroke = new System.Windows.Media.SolidColorBrush(acento),
                StrokeThickness = 3,
            };
        }

        private void ActualizarBotonTema()
        {
            var actual = TemaManager.Actual;
            btnTema.Icon = new SymbolIcon
            {
                Symbol = actual.SigueAlSistema ? SymbolRegular.Desktop24
                       : actual.EsOscuro ? SymbolRegular.WeatherMoon24
                       : SymbolRegular.WeatherSunny24,
            };
            btnTema.ToolTip = $"Tema: {actual.Nombre} (clic para elegir otro)";
        }

        // ── Actualización automática ──
        private GocDeployManager.Infrastructure.Actualizacion.ManifiestoDeActualizacion _nueva;
        private bool _actualizando;

        /// <summary>Consulta el origen en segundo plano: un origen caído nunca estorba, solo se anota en el log.</summary>
        public async System.Threading.Tasks.Task BuscarActualizacionAsync(bool avisarSiEstaAlDia = false)
        {
            var actualizador = _bootstrapper.Actualizador;
            if (actualizador == null) return;
            try
            {
                var m = await actualizador.BuscarAsync();
                if (m == null) { if (avisarSiEstaAlDia) MostrarAviso("Estás al día", $"Tienes la versión {Bootstrapper.VersionActual}, la más reciente.", InfoBarSeverity.Success, false); return; }
                _nueva = m;
                var notas = string.IsNullOrWhiteSpace(m.Notas) ? "" : " " + m.Notas;
                var instalada = GocDeployManager.UI.Actualizacion.InstalacionDeActualizacion.EsAplicacionInstalada();
                MostrarAviso($"Hay una versión nueva: {m.Version} (tienes la {Bootstrapper.VersionActual})",
                    instalada ? notas.Trim() : "Esta copia no está instalada con el instalador, así que no se actualiza sola.", InfoBarSeverity.Informational, instalada);
            }
            catch (Exception ex)
            {
                _bootstrapper.Logger?.Warn("No se pudo buscar actualizaciones: " + ex.Message);
                if (avisarSiEstaAlDia) MostrarAviso("No se pudo buscar actualizaciones", ex.Message, InfoBarSeverity.Warning, false);
            }
        }

        private void MostrarAviso(string titulo, string mensaje, InfoBarSeverity severidad, bool conBoton)
        {
            barraActualizacion.Title = titulo;
            barraActualizacion.Message = mensaje;
            barraActualizacion.Severity = severidad;
            btnActualizar.Visibility = conBoton ? Visibility.Visible : Visibility.Collapsed;
            barraActualizacion.IsOpen = true;
        }

        private bool HayDespliegueEnCurso() =>
            _paginas.TryGetValue(typeof(DespliegueView), out var p) && p is DespliegueView v && v.DataContext is DespliegueViewModel vm && vm.EstaDesplegando;

        private async void Actualizar_Click(object sender, RoutedEventArgs e)
        {
            if (_nueva == null || _actualizando) return;
            if (HayDespliegueEnCurso())
            {
                MostrarAviso("Hay un despliegue en curso", "Espera a que termine para actualizar: la aplicación se cierra y se vuelve a abrir.", InfoBarSeverity.Warning, true);
                return;
            }

            _actualizando = true;
            btnActualizar.IsEnabled = false;
            progresoActualizacion.Visibility = Visibility.Visible;
            barraActualizacion.Title = $"Descargando la versión {_nueva.Version}...";
            try
            {
                var avance = new Progress<int>(p => progresoActualizacion.Value = p);
                var paquete = await _bootstrapper.Actualizador.PrepararAsync(_nueva, GocDeployManager.UI.Actualizacion.InstalacionDeActualizacion.CarpetaDeTrabajo, avance);

                // Pudo empezar un despliegue mientras se descargaba.
                if (HayDespliegueEnCurso())
                {
                    MostrarAviso("Hay un despliegue en curso", "La actualización está lista, pero no se instala hasta que termine el despliegue. Vuelve a pulsar «Actualizar ahora».", InfoBarSeverity.Warning, true);
                    return;
                }

                _bootstrapper.Logger?.Info($"Actualizando de {Bootstrapper.VersionActual} a {_nueva.Version}.");
                GocDeployManager.UI.Actualizacion.InstalacionDeActualizacion.Lanzar(paquete);
                System.Windows.Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                _bootstrapper.Logger?.Warn("Falló la actualización: " + ex.Message);
                MostrarAviso("No se pudo actualizar", ex.Message + " La versión instalada sigue intacta.", InfoBarSeverity.Error, true);
            }
            finally
            {
                _actualizando = false;
                btnActualizar.IsEnabled = true;
                progresoActualizacion.Visibility = Visibility.Collapsed;
            }
        }

        // Las páginas se conservan: un despliegue en curso no debe perderse al navegar.
        private readonly System.Collections.Generic.Dictionary<Type, object> _paginas =
            new System.Collections.Generic.Dictionary<Type, object>();

        private object CrearPagina(Type tipo)
        {
            if (_paginas.TryGetValue(tipo, out var existente)) return existente;

            object pagina = null;
            if (tipo == typeof(DespliegueView)) pagina = new DespliegueView(_bootstrapper, _sesion);
            else if (tipo == typeof(HistorialView)) pagina = new HistorialView(_bootstrapper, _sesion);
            else if (tipo == typeof(ConfiguracionView)) pagina = new ConfiguracionView(_bootstrapper, _sesion);

            if (pagina != null) _paginas[tipo] = pagina;
            return pagina;
        }

        private sealed class ProveedorDePaginas : INavigationViewPageProvider
        {
            private readonly Func<Type, object> _fabrica;
            public ProveedorDePaginas(Func<Type, object> fabrica) { _fabrica = fabrica; }
            public object GetPage(Type pageType) => _fabrica(pageType);
        }
    }
}
