using System.Windows;
using System.Windows.Media;

namespace GocDeployManager.UI.Tema
{
    /// <summary>
    /// A partir de UN color de fondo calcula los recursos de fondo de WPF UI (aplicación, paneles, menús, cajas). Los pinceles de
    /// WPF UI se definen sobre estos colores, y las tarjetas y controles son superposiciones translúcidas, así que el resto de
    /// la interfaz se tiñe sola.
    /// </summary>
    public static class PaletaDeFondos
    {
        public static ResourceDictionary Crear(Color fondo, bool oscuro)
        {
            var d = new ResourceDictionary();
            // WPF UI define cada pincel con el color ya resuelto, no enlazado: hay que fijar color y pincel.
            void Poner(string clave, Color color)
            {
                d[clave] = color;
                d[clave == "ApplicationBackgroundColor" ? "ApplicationBackgroundBrush" : clave + "Brush"] = new SolidColorBrush(color);
            }

            if (oscuro)
            {
                Poner("ApplicationBackgroundColor", fondo);
                Poner("SolidBackgroundFillColorBase", fondo);
                Poner("SolidBackgroundFillColorBaseAlt", Mezclar(fondo, Colors.Black, 0.35));
                Poner("SolidBackgroundFillColorSecondary", Mezclar(fondo, Colors.Black, 0.15));
                Poner("SolidBackgroundFillColorTertiary", Mezclar(fondo, Colors.White, 0.04));
                Poner("SolidBackgroundFillColorQuarternary", Mezclar(fondo, Colors.White, 0.08));
                Poner("LayerFillColorDefault", Mezclar(fondo, Colors.White, 0.06));
                Poner("LayerOnMicaBaseAltFillColorDefault", Mezclar(fondo, Colors.White, 0.06));
                Poner("LayerOnMicaBaseAltFillColorTertiary", Mezclar(fondo, Colors.White, 0.08));
                Poner("AcrylicBackgroundFillColorDefault", Mezclar(fondo, Colors.White, 0.09));
                Poner("ControlSolidFillColorDefault", Mezclar(fondo, Colors.White, 0.16));
            }
            else
            {
                Poner("ApplicationBackgroundColor", fondo);
                Poner("SolidBackgroundFillColorBase", fondo);
                Poner("SolidBackgroundFillColorBaseAlt", Mezclar(fondo, Colors.Black, 0.04));
                Poner("SolidBackgroundFillColorSecondary", Mezclar(fondo, Colors.Black, 0.03));
                Poner("SolidBackgroundFillColorTertiary", Mezclar(fondo, Colors.White, 0.5));
                Poner("SolidBackgroundFillColorQuarternary", Mezclar(fondo, Colors.White, 0.7));
                Poner("LayerOnMicaBaseAltFillColorDefault", Mezclar(fondo, Colors.White, 0.5));
                Poner("AcrylicBackgroundFillColorDefault", Mezclar(fondo, Colors.White, 0.75));
                Poner("ControlSolidFillColorDefault", Mezclar(fondo, Colors.White, 0.85));
            }

            return d;
        }

        /// <summary>Mezcla <paramref name="a"/> con <paramref name="b"/>: 0 = a, 1 = b. Siempre opaco.</summary>
        public static Color Mezclar(Color a, Color b, double cantidad) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * cantidad),
            (byte)(a.G + (b.G - a.G) * cantidad),
            (byte)(a.B + (b.B - a.B) * cantidad));
    }
}
