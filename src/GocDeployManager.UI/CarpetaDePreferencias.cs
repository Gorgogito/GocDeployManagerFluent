using System;
using System.IO;

namespace GocDeployManager.UI
{
    /// <summary>
    /// Carpeta donde se guardan las preferencias del usuario de Windows (tema, carpetas locales): %AppData%\GocDeployManager.
    /// La variable de entorno GOCDEPLOY_PREFERENCIAS la reemplaza; la usan las pruebas automáticas para no tocar las preferencias reales.
    /// </summary>
    internal static class CarpetaDePreferencias
    {
        public const string VariableDeEntorno = "GOCDEPLOY_PREFERENCIAS";

        public static string Ruta
        {
            get
            {
                var desvio = Environment.GetEnvironmentVariable(VariableDeEntorno);
                return !string.IsNullOrWhiteSpace(desvio)
                    ? desvio
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GocDeployManager");
            }
        }
    }
}
