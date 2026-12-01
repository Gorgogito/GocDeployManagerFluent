using System.Windows;
using System.Windows.Input;
using GocDeployManager.Domain.Entities;
using GocDeployManager.UI.Shell;
using GocDeployManager.UI.Tema;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Login
{
    public partial class LoginWindow : FluentWindow
    {
        private readonly Bootstrapper _bootstrapper;
        private bool _primerArranque;

        public LoginWindow(Bootstrapper bootstrapper)
        {
            _bootstrapper = bootstrapper;
            InitializeComponent();
            Loaded += (s, e) =>
            {
                TemaManager.Registrar(this);
                Inicializar();
            };
        }

        private void Inicializar()
        {
            try
            {
                if (_bootstrapper.Usuarios.ObtenerTodos().Count == 0)
                    EntrarModoPrimerArranque();
            }
            catch (System.Exception ex)
            {
                MostrarError("No se pudo conectar con la base de datos: " + ex.Message);
            }
            txtUsuario.Focus();
        }

        private void EntrarModoPrimerArranque()
        {
            _primerArranque = true;
            lblTitulo.Text = "Crear usuario administrador";
            txtNombreVisible.Visibility = Visibility.Visible;
            txtConfirmar.Visibility = Visibility.Visible;
            btnAccion.Content = "Crear y continuar";
        }

        private void Txt_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            BtnAccion_Click(sender, e);
        }

        private void BtnAccion_Click(object sender, RoutedEventArgs e)
        {
            barraError.IsOpen = false;
            if (_primerArranque) CrearPrimerAdministrador(); else IniciarSesion();
        }

        private void CrearPrimerAdministrador()
        {
            var usuario = txtUsuario.Text.Trim();
            var nombre = txtNombreVisible.Text.Trim();
            var clave = txtContrasena.Password;

            if (usuario.Length == 0 || nombre.Length == 0 || clave.Length == 0)
            {
                MostrarError("Todos los campos son obligatorios.");
                return;
            }
            if (clave != txtConfirmar.Password)
            {
                MostrarError("Las contraseñas no coinciden.");
                return;
            }

            var resultado = _bootstrapper.Usuarios.CrearUsuario(usuario, nombre, RolUsuario.Administrador, clave);
            if (resultado.IsFailure)
            {
                MostrarError(resultado.Error);
                return;
            }

            _primerArranque = false;
            lblTitulo.Text = "Usuario creado. Inicia sesión";
            txtNombreVisible.Visibility = Visibility.Collapsed;
            txtConfirmar.Visibility = Visibility.Collapsed;
            txtContrasena.Password = string.Empty;
            btnAccion.Content = "Ingresar";
        }

        private void IniciarSesion()
        {
            var resultado = _bootstrapper.Autenticacion.IniciarSesion(txtUsuario.Text.Trim(), txtContrasena.Password);
            if (resultado.IsFailure)
            {
                MostrarError(resultado.Error);
                return;
            }

            var shell = new ShellWindow(_bootstrapper, resultado.Value);
            shell.Closed += (s, a) => Close();
            Hide();
            shell.Show();
        }

        private void MostrarError(string mensaje)
        {
            barraError.Message = mensaje;
            barraError.IsOpen = true;
        }
    }
}
