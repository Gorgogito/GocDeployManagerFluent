using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using Wpf.Ui.Appearance;

namespace GocDeployManager.UI.Tema
{
    public enum ModoTema
    {
        Sistema,
        Claro,
        Oscuro,
    }

    /// <summary>
    /// Aplica y recuerda el tema de la aplicación. La preferencia se guarda por usuario de Windows en
    /// %AppData%\GocDeployManager\preferencias.json (la carpeta de la app puede ser de solo lectura).
    /// En modo Sistema las ventanas registradas siguen los cambios de tema de Windows en vivo.
    /// </summary>
    public static class TemaManager
    {
        private sealed class Preferencias
        {
            public string Tema { get; set; } = nameof(ModoTema.Sistema);
        }

        private static readonly string RutaPreferencias = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GocDeployManager", "preferencias.json");

        private static readonly List<Window> Ventanas = new List<Window>();

        public static ModoTema Modo { get; private set; } = ModoTema.Sistema;

        /// <summary>Lee la preferencia guardada y la aplica. Llamar al iniciar, antes de mostrar ventanas.</summary>
        public static void Iniciar()
        {
            Modo = Leer();
            Aplicar();
        }

        /// <summary>Registra una ventana para que siga el tema del sistema cuando corresponda.</summary>
        public static void Registrar(Window ventana)
        {
            if (Ventanas.Contains(ventana)) return;
            Ventanas.Add(ventana);
            ventana.Closed += (s, e) => Ventanas.Remove(ventana);
            if (Modo == ModoTema.Sistema) SystemThemeWatcher.Watch(ventana);
        }

        public static void Establecer(ModoTema modo)
        {
            Modo = modo;
            Guardar();
            Aplicar();

            foreach (var ventana in Ventanas)
            {
                if (modo == ModoTema.Sistema) SystemThemeWatcher.Watch(ventana);
                else SystemThemeWatcher.UnWatch(ventana);
            }
        }

        /// <summary>Siguiente modo en el ciclo Sistema → Claro → Oscuro.</summary>
        public static ModoTema Siguiente(ModoTema actual) => (ModoTema)(((int)actual + 1) % 3);

        public static string Describir(ModoTema modo)
        {
            switch (modo)
            {
                case ModoTema.Claro: return "Claro";
                case ModoTema.Oscuro: return "Oscuro";
                default: return "Sistema";
            }
        }

        private static void Aplicar()
        {
            switch (Modo)
            {
                case ModoTema.Claro:
                    ApplicationThemeManager.Apply(ApplicationTheme.Light);
                    break;
                case ModoTema.Oscuro:
                    ApplicationThemeManager.Apply(ApplicationTheme.Dark);
                    break;
                default:
                    ApplicationThemeManager.ApplySystemTheme();
                    break;
            }
        }

        private static ModoTema Leer()
        {
            try
            {
                if (!File.Exists(RutaPreferencias)) return ModoTema.Sistema;
                var prefs = JsonSerializer.Deserialize<Preferencias>(File.ReadAllText(RutaPreferencias));
                return Enum.TryParse(prefs?.Tema, out ModoTema modo) ? modo : ModoTema.Sistema;
            }
            catch
            {
                // Una preferencia ilegible nunca debe impedir abrir la aplicación.
                return ModoTema.Sistema;
            }
        }

        private static void Guardar()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RutaPreferencias));
                File.WriteAllText(RutaPreferencias, JsonSerializer.Serialize(new Preferencias { Tema = Modo.ToString() }));
            }
            catch
            {
                // Si no se puede guardar, el tema igual se aplica en esta sesión.
            }
        }
    }
}
