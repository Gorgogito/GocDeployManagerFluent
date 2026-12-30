using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace GocDeployManager.UI.Tema
{
    /// <summary>
    /// Un tema de la aplicación. Claro y Oscuro son los de WPF UI tal cual (con el color de acento de Windows); «Sistema» sigue a
    /// Windows. Los demás son paletas propias: parten de la base clara u oscura y fijan el color de fondo y el de acento.
    /// </summary>
    public sealed class DefinicionTema
    {
        public string Id { get; }
        public string Nombre { get; }
        public ApplicationTheme Base { get; }
        public bool SigueAlSistema { get; }

        /// <summary>Color de fondo de la aplicación; null en los temas de WPF UI sin personalizar.</summary>
        public Color? Fondo { get; }

        /// <summary>Color de acento (botones principales, selección); null = el de Windows.</summary>
        public Color? Acento { get; }

        public bool EsPersonalizado => Fondo.HasValue || Acento.HasValue;
        public bool EsOscuro => Base == ApplicationTheme.Dark;

        internal DefinicionTema(string id, string nombre, ApplicationTheme tema, bool sigueAlSistema = false, string fondo = null, string acento = null)
        {
            Id = id;
            Nombre = nombre;
            Base = tema;
            SigueAlSistema = sigueAlSistema;
            if (fondo != null) Fondo = (Color)ColorConverter.ConvertFromString(fondo);
            if (acento != null) Acento = (Color)ColorConverter.ConvertFromString(acento);
        }
    }

    public static class CatalogoDeTemas
    {
        public const string IdSistema = "Sistema";
        public const string IdClaro = "Claro";
        public const string IdOscuro = "Oscuro";

        // Los de siempre. Sus ids son los que ya están guardados en las preferencias de los usuarios: no cambiarlos.
        public static readonly DefinicionTema Sistema = new DefinicionTema(IdSistema, "Sistema", ApplicationTheme.Unknown, sigueAlSistema: true);
        public static readonly DefinicionTema Claro = new DefinicionTema(IdClaro, "Claro", ApplicationTheme.Light);
        public static readonly DefinicionTema Oscuro = new DefinicionTema(IdOscuro, "Oscuro", ApplicationTheme.Dark);

        public static readonly IReadOnlyList<DefinicionTema> Predeterminados = new[] { Sistema, Claro, Oscuro };

        public static readonly IReadOnlyList<DefinicionTema> Oscuros = new[]
        {
            new DefinicionTema("Oceano", "Océano", ApplicationTheme.Dark, fondo: "#0B1A2B", acento: "#4DA3FF"),
            new DefinicionTema("Bosque", "Bosque", ApplicationTheme.Dark, fondo: "#0E1A14", acento: "#4CC38A"),
            new DefinicionTema("Atardecer", "Atardecer", ApplicationTheme.Dark, fondo: "#1D1311", acento: "#FF8A4C"),
            new DefinicionTema("Medianoche", "Medianoche", ApplicationTheme.Dark, fondo: "#141022", acento: "#B18CFF"),
            new DefinicionTema("AltoContraste", "Alto contraste", ApplicationTheme.Dark, fondo: "#000000", acento: "#FFD400"),
        };

        public static readonly IReadOnlyList<DefinicionTema> Claros = new[]
        {
            new DefinicionTema("Menta", "Menta", ApplicationTheme.Light, fondo: "#EAF6F3", acento: "#0B7A6B"),
            new DefinicionTema("Arena", "Arena", ApplicationTheme.Light, fondo: "#F6F0E6", acento: "#A84F0C"),
            new DefinicionTema("Lavanda", "Lavanda", ApplicationTheme.Light, fondo: "#F1EEFA", acento: "#5B3FC0"),
        };

        public static IReadOnlyList<DefinicionTema> Todos { get; } = Predeterminados.Concat(Oscuros).Concat(Claros).ToList();

        /// <summary>El tema con ese id; si no existe (preferencia antigua o dañada) se vuelve a «Sistema».</summary>
        public static DefinicionTema Buscar(string id) => Todos.FirstOrDefault(t => t.Id == id) ?? Sistema;
    }
}
