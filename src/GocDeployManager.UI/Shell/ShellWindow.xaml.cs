using System;
using System.Windows;
using GocDeployManager.Application.Auth;
using GocDeployManager.Domain.Entities;
using GocDeployManager.UI.Shell.Pages;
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

            Loaded += (s, e) => navegacion.Navigate(typeof(DespliegueView));
        }

        private object CrearPagina(Type tipo)
        {
            if (tipo == typeof(DespliegueView)) return new DespliegueView(_bootstrapper, _sesion);
            if (tipo == typeof(HistorialView)) return new HistorialView(_bootstrapper, _sesion);
            if (tipo == typeof(ConfiguracionView)) return new ConfiguracionView(_bootstrapper, _sesion);
            return null;
        }

        private sealed class ProveedorDePaginas : INavigationViewPageProvider
        {
            private readonly Func<Type, object> _fabrica;
            public ProveedorDePaginas(Func<Type, object> fabrica) { _fabrica = fabrica; }
            public object GetPage(Type pageType) => _fabrica(pageType);
        }
    }
}
