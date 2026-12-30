using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GocDeployManager.Application.Deploy
{
    /// <summary>
    /// Ambientes donde un despliegue exige confirmación explícita (p. ej. Producción). Se configuran por nombre
    /// en appsettings; la comparación ignora mayúsculas y tildes ("produccion" = "Producción").
    /// </summary>
    public sealed class AmbientesCriticos
    {
        public static readonly string[] PorDefecto = { "Producción" };

        private readonly HashSet<string> _nombres;

        public AmbientesCriticos(IEnumerable<string> nombres)
        {
            var lista = (nombres ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            _nombres = new HashSet<string>(lista.Select(Normalizar));
        }

        public bool EsCritico(string nombreAmbiente) =>
            !string.IsNullOrWhiteSpace(nombreAmbiente) && _nombres.Contains(Normalizar(nombreAmbiente));

        /// <summary>¿Lo escrito por el operador equivale al nombre del ambiente?</summary>
        public static bool Coincide(string escrito, string nombreAmbiente) =>
            !string.IsNullOrWhiteSpace(escrito) && Normalizar(escrito) == Normalizar(nombreAmbiente ?? string.Empty);

        public static string Normalizar(string texto)
        {
            var descompuesto = (texto ?? string.Empty).Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(descompuesto.Length);
            foreach (var c in descompuesto)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToUpperInvariant(c));
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
