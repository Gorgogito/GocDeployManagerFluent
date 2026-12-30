using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace GocDeployManager.UI.Shell.Pages
{
    /// <summary>
    /// Recuerda, por usuario de Windows, la carpeta local usada para cada sistema
    /// (%AppData%\GocDeployManager\carpetas-locales.json).
    /// </summary>
    internal static class CarpetasLocales
    {
        private static readonly string Ruta = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GocDeployManager", "carpetas-locales.json");

        public static Dictionary<string, string> Leer()
        {
            try
            {
                if (File.Exists(Ruta))
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Ruta))
                        ?? new Dictionary<string, string>();
            }
            catch
            {
                // Una preferencia ilegible nunca debe impedir usar la pantalla.
            }

            return new Dictionary<string, string>();
        }

        public static void Guardar(Dictionary<string, string> carpetas)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Ruta));
                File.WriteAllText(Ruta, JsonSerializer.Serialize(carpetas));
            }
            catch
            {
                // Si no se puede guardar, solo se pierde el recordatorio.
            }
        }
    }
}
