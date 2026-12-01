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
            };
        }

        private void Tema_Click(object sender, RoutedEventArgs e)
        {
            TemaManager.Establecer(TemaManager.Siguiente(TemaManager.Modo));
            ActualizarBotonTema();
        }

        private void ActualizarBotonTema()
        {
            var modo = TemaManager.Modo;
            var siguiente = TemaManager.Siguiente(modo);
            btnTema.Icon = new SymbolIcon
            {
                Symbol = modo == ModoTema.Claro ? SymbolRegular.WeatherSunny24
                       : modo == ModoTema.Oscuro ? SymbolRegular.WeatherMoon24
                       : SymbolRegular.Desktop24,
            };
            btnTema.ToolTip = $"Tema: {TemaManager.Describir(modo)} (clic para cambiar a {TemaManager.Describir(siguiente)})";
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
