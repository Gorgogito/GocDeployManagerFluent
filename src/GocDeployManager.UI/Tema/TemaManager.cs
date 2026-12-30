using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace GocDeployManager.UI.Tema
{
    /// <summary>
    /// Aplica y recuerda el tema de la aplicación (ver <see cref="CatalogoDeTemas"/>). La preferencia se guarda por usuario de
    /// Windows en %AppData%\GocDeployManager\preferencias.json (la carpeta de la app puede ser de solo lectura).
    /// En modo Sistema las ventanas registradas siguen los cambios de tema de Windows en vivo.
    /// </summary>
    public static class TemaManager
    {
        private sealed class Preferencias
        {
            public string Tema { get; set; } = CatalogoDeTemas.IdSistema;
        }

        private static readonly string RutaPreferencias = Path.Combine(CarpetaDePreferencias.Ruta, "preferencias.json");

        private static readonly List<Window> Ventanas = new List<Window>();

        // Colores propios de los temas personalizados: un diccionario al final de los recursos de la aplicación que se quita y se
        // vuelve a armar en cada cambio, de modo que Claro y Oscuro nunca arrastran nada de un tema anterior.
        private static ResourceDictionary _paleta;

        public static DefinicionTema Actual { get; private set; } = CatalogoDeTemas.Sistema;

        /// <summary>Se dispara tras aplicar un tema (el menú de temas y el botón se actualizan).</summary>
        public static event EventHandler Cambiado;

        /// <summary>Lee la preferencia guardada y la aplica. Llamar al iniciar, antes de mostrar ventanas.</summary>
        public static void Iniciar()
        {
            Actual = CatalogoDeTemas.Buscar(Leer());
            Aplicar();
        }

        /// <summary>Registra una ventana para que siga el tema (y el del sistema cuando corresponda).</summary>
        public static void Registrar(Window ventana)
        {
            if (Ventanas.Contains(ventana)) return;
            Ventanas.Add(ventana);
            ventana.Closed += (s, e) => Ventanas.Remove(ventana);
            AjustarVentana(ventana);
        }

        public static void Establecer(string id) // el orden importa: Aplicar() antes de AjustarVentana()
        {
            Actual = CatalogoDeTemas.Buscar(id);
            Guardar();
            Aplicar();
            foreach (var ventana in Ventanas.ToList())
                AjustarVentana(ventana);
            Cambiado?.Invoke(null, EventArgs.Empty);
        }

        private static void AjustarVentana(Window ventana)
        {
            if (Actual.SigueAlSistema) SystemThemeWatcher.Watch(ventana);
            else SystemThemeWatcher.UnWatch(ventana);

            // Mica deja ver el fondo de pantalla a través de la ventana y taparía el color de fondo de una paleta propia.
            if (ventana is FluentWindow fluente)
                fluente.WindowBackdropType = Actual.EsPersonalizado ? WindowBackdropType.None : WindowBackdropType.Mica;

            // WPF UI pinta el fondo de la ventana al aplicar el tema y al cambiar el material, antes de que exista la paleta propia: se enlaza al pincel nuevo (al final).
            if (Actual.Fondo.HasValue) ventana.SetResourceReference(Window.BackgroundProperty, "ApplicationBackgroundBrush");
        }

        private static void Aplicar()
        {
            var recursos = System.Windows.Application.Current.Resources;
            if (_paleta != null)
            {
                recursos.MergedDictionaries.Remove(_paleta);
                _paleta = null;
            }

            if (Actual.SigueAlSistema)
            {
                ApplicationThemeManager.ApplySystemTheme();
                return;
            }

            ApplicationThemeManager.Apply(Actual.Base); // restablece también el acento de Windows
            if (!Actual.EsPersonalizado) return;

            if (Actual.Acento.HasValue)
                ApplicationAccentColorManager.Apply(Actual.Acento.Value, Actual.Base);

            if (Actual.Fondo.HasValue)
            {
                _paleta = PaletaDeFondos.Crear(Actual.Fondo.Value, Actual.EsOscuro);
                recursos.MergedDictionaries.Add(_paleta);
            }
        }

        private static string Leer()
        {
            try
            {
                if (!File.Exists(RutaPreferencias)) return CatalogoDeTemas.IdSistema;
                return JsonSerializer.Deserialize<Preferencias>(File.ReadAllText(RutaPreferencias))?.Tema ?? CatalogoDeTemas.IdSistema;
            }
            catch
            {
                // Una preferencia ilegible nunca debe impedir abrir la aplicación.
                return CatalogoDeTemas.IdSistema;
            }
        }

        private static void Guardar()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RutaPreferencias));
                File.WriteAllText(RutaPreferencias, JsonSerializer.Serialize(new Preferencias { Tema = Actual.Id }));
            }
            catch
            {
                // Si no se puede guardar, el tema igual se aplica en esta sesión.
            }
        }
    }
}
