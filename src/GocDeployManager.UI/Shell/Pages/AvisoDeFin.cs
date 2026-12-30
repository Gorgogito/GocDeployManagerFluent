using System;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace GocDeployManager.UI.Shell.Pages
{
    /// <summary>
    /// Avisa al operador de que el despliegue terminó cuando no está mirando la aplicación: parpadea el botón de la barra de
    /// tareas hasta que vuelva a ella, lo deja en verde (éxito) o rojo (error) y, si se desea, suena. Si la ventana ya está
    /// al frente no hace nada: el resultado se ve en pantalla.
    /// </summary>
    public static class AvisoDeFin
    {
        public static void Avisar(Window ventana, bool exito, bool sonido)
        {
            if (ventana == null || ventana.IsActive) return;

            var info = ventana.TaskbarItemInfo ?? (ventana.TaskbarItemInfo = new TaskbarItemInfo());
            info.ProgressValue = 1;
            info.ProgressState = exito ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.Error;

            // El indicador se quita solo al volver a la aplicación.
            void Quitar(object s, EventArgs e)
            {
                info.ProgressState = TaskbarItemProgressState.None;
                ventana.Activated -= Quitar;
            }
            ventana.Activated += Quitar;

            Parpadear(ventana);
            if (sonido)
                (exito ? SystemSounds.Asterisk : SystemSounds.Hand).Play();
        }

        private static void Parpadear(Window ventana)
        {
            var identificador = new WindowInteropHelper(ventana).Handle;
            if (identificador == IntPtr.Zero) return;

            var datos = new FLASHWINFO
            {
                cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
                hwnd = identificador,
                dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG, // hasta que la ventana vuelva al frente
                uCount = uint.MaxValue,
            };
            FlashWindowEx(ref datos);
        }

        private const uint FLASHW_ALL = 3;
        private const uint FLASHW_TIMERNOFG = 12;

        [StructLayout(LayoutKind.Sequential)]
        private struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);
    }
}
