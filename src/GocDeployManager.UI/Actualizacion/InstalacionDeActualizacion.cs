using System;
using System.Diagnostics;
using System.IO;

namespace GocDeployManager.UI.Actualizacion
{
    /// <summary>Aplica un paquete ya verificado: lanza su install.ps1 sobre la carpeta de esta instalación y deja que cierre y reabra la app.</summary>
    public static class InstalacionDeActualizacion
    {
        public static string CarpetaDeTrabajo => Path.Combine(Path.GetTempPath(), "GocDeployManager-actualizacion");

        /// <summary>Solo una app instalada por install.ps1 se actualiza sola; una compilada en desarrollo no.</summary>
        public static bool EsAplicacionInstalada() => File.Exists(Path.Combine(AppContext.BaseDirectory, "uninstall.ps1"));

        /// <summary>Argumentos de powershell.exe para instalar el paquete extraído en <paramref name="carpetaInstalacion"/>.</summary>
        public static string ArgumentosDe(string paqueteExtraido, string carpetaInstalacion) =>
            $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{Path.Combine(paqueteExtraido, "install.ps1")}\" " +
            $"-Destino \"{carpetaInstalacion.TrimEnd('\\', '/')}\" -SinAccesos -Reiniciar";

        public static void Lanzar(string paqueteExtraido)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = ArgumentosDe(paqueteExtraido, AppContext.BaseDirectory),
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = paqueteExtraido,
            });
        }

        /// <summary>Borra lo que dejaron actualizaciones anteriores (el instalador corre desde esa carpeta, por eso no se borra al terminar).</summary>
        public static void LimpiarRestos()
        {
            try { if (Directory.Exists(CarpetaDeTrabajo)) Directory.Delete(CarpetaDeTrabajo, true); } catch { /* en uso o sin permiso: queda para la próxima */ }
        }
    }
}
