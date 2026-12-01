using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Domain.Entities;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Shell.Pages.Configuracion
{
    public partial class UsuariosTab : UserControl
    {
        private sealed class Fila
        {
            public string NombreUsuario { get; set; }
            public string NombreVisible { get; set; }
            public string Rol { get; set; }
            public string Activo { get; set; }
            public string Bitbucket { get; set; }
            public AppUser Entidad { get; set; }
        }

        private readonly Bootstrapper _bootstrapper;

        public UsuariosTab(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();

            var roles = Enum.GetValues(typeof(RolUsuario)).Cast<RolUsuario>().ToList();
            comboRol.ItemsSource = roles;
            nuRol.ItemsSource = roles;
            nuRol.SelectedItem = RolUsuario.Operador;

            Cargar();
        }

        private Fila Seleccionada => grid.SelectedItem as Fila;

        private void Cargar(string seleccionar = null)
        {
            try
            {
                var filas = _bootstrapper.Usuarios.ObtenerTodos().Select(u => new Fila
                {
                    NombreUsuario = u.NombreUsuario,
                    NombreVisible = u.NombreVisible,
                    Rol = u.Rol.ToString(),
                    Activo = u.Activo ? "Sí" : "No",
                    Bitbucket = string.IsNullOrEmpty(u.UsuarioBitbucket) ? "—" : u.UsuarioBitbucket,
                    Entidad = u,
                }).ToList();

                grid.ItemsSource = filas;
                grid.SelectedItem = filas.FirstOrDefault(f => f.NombreUsuario == seleccionar);
                if (grid.SelectedItem == null) MostrarDetalle(null);
            }
            catch (Exception ex)
            {
                Ayudas.Mostrar(barra, ex.Message);
            }
        }

        private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Seleccionada != null) panelNuevo.Visibility = Visibility.Collapsed;
            MostrarDetalle(Seleccionada?.Entidad);
        }

        private void MostrarDetalle(AppUser u)
        {
            rsClave.Password = string.Empty;
            bbClave.Password = string.Empty;

            if (u == null)
            {
                panelDetalle.Visibility = Visibility.Collapsed;
                placeholder.Visibility = panelNuevo.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                return;
            }

            placeholder.Visibility = Visibility.Collapsed;
            panelDetalle.Visibility = Visibility.Visible;
            lblUsuario.Text = $"{u.NombreVisible} ({u.NombreUsuario})";
            comboRol.SelectedItem = u.Rol;
            btnEstado.Content = u.Activo ? "Desactivar" : "Activar";
            bbUsuario.Text = u.UsuarioBitbucket ?? string.Empty;
            lblBitbucket.Text = string.IsNullOrEmpty(u.UsuarioBitbucket) ? "Sin configurar." : $"Configurado como {u.UsuarioBitbucket}.";
        }

        private void Nuevo_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            grid.SelectedItem = null;
            nuUsuario.Text = nuNombre.Text = string.Empty;
            nuClave.Password = string.Empty;
            placeholder.Visibility = Visibility.Collapsed;
            panelDetalle.Visibility = Visibility.Collapsed;
            panelNuevo.Visibility = Visibility.Visible;
            nuUsuario.Focus();
        }

        private void CancelarNuevo_Click(object sender, RoutedEventArgs e)
        {
            panelNuevo.Visibility = Visibility.Collapsed;
            placeholder.Visibility = Visibility.Visible;
        }

        private void Crear_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            var usuario = nuUsuario.Text.Trim();
            var nombre = nuNombre.Text.Trim();
            if (usuario.Length == 0 || nombre.Length == 0 || nuClave.Password.Length == 0)
            {
                Ayudas.Mostrar(barra, "Usuario, nombre y contraseña son obligatorios.");
                return;
            }

            var resultado = _bootstrapper.Usuarios.CrearUsuario(usuario, nombre, (RolUsuario)nuRol.SelectedItem, nuClave.Password);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            panelNuevo.Visibility = Visibility.Collapsed;
            Cargar(usuario);
            Ayudas.Exito(barra, $"Usuario '{usuario}' creado. Configura sus credenciales de Bitbucket para que pueda desplegar.");
        }

        private void GuardarRol_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (Seleccionada == null || !(comboRol.SelectedItem is RolUsuario rol)) return;

            var resultado = _bootstrapper.Usuarios.CambiarRol(Seleccionada.NombreUsuario, rol);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            var nombre = Seleccionada.NombreUsuario;
            Cargar(nombre);
            Ayudas.Exito(barra, $"'{nombre}' ahora es {rol}.");
        }

        private void Estado_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (Seleccionada == null) return;

            var nombre = Seleccionada.NombreUsuario;
            var resultado = _bootstrapper.Usuarios.CambiarEstado(nombre, !Seleccionada.Entidad.Activo);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar(nombre);
        }

        private void Resetear_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (Seleccionada == null) return;
            if (rsClave.Password.Length == 0) { Ayudas.Mostrar(barra, "Escribe la nueva contraseña."); return; }

            var resultado = _bootstrapper.Usuarios.ResetearContrasena(Seleccionada.NombreUsuario, rsClave.Password);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            rsClave.Password = string.Empty;
            Ayudas.Exito(barra, "Contraseña actualizada.");
        }

        private void Bitbucket_Click(object sender, RoutedEventArgs e)
        {
            Ayudas.Limpiar(barra);
            if (Seleccionada == null) return;

            var usuarioBb = bbUsuario.Text.Trim();
            if (usuarioBb.Length == 0 || bbClave.Password.Length == 0)
            {
                Ayudas.Mostrar(barra, "El usuario y la contraseña de Bitbucket son obligatorios.");
                return;
            }

            var nombre = Seleccionada.NombreUsuario;
            var resultado = _bootstrapper.Usuarios.EstablecerCredencialesBitbucket(nombre, usuarioBb, bbClave.Password);
            if (resultado.IsFailure) { Ayudas.Mostrar(barra, resultado.Error); return; }

            Cargar(nombre);
            Ayudas.Exito(barra, "Credenciales de Bitbucket guardadas.");
        }
    }
}
