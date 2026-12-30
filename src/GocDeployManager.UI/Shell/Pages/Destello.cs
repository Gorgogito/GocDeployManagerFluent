using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GocDeployManager.UI.Shell.Pages
{
    /// <summary>
    /// Destello naranja animado que indica trabajo en curso: alterna asteriscos que crecen y
    /// se encogen. Solo consume el temporizador mientras está visible.
    /// </summary>
    public sealed class Destello : TextBlock
    {
        private static readonly string[] Cuadros = { "·", "✢", "✳", "✶", "✻", "✽", "✻", "✶", "✳", "✢" };

        private readonly DispatcherTimer _temporizador = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        private int _cuadro;

        public Destello()
        {
            Text = Cuadros[0];
            // Ancho fijo: cada asterisco mide distinto y el texto contiguo no debe moverse.
            Width = 20;
            Height = 20;
            FontSize = 16;
            FontFamily = new FontFamily("Segoe UI Symbol");
            TextAlignment = TextAlignment.Center;
            var naranja = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x57));
            naranja.Freeze();
            Foreground = naranja;

            _temporizador.Tick += (s, e) => Text = Cuadros[_cuadro = (_cuadro + 1) % Cuadros.Length];
            IsVisibleChanged += (s, e) => _temporizador.IsEnabled = IsVisible;
            Unloaded += (s, e) => _temporizador.Stop();
        }
    }
}
