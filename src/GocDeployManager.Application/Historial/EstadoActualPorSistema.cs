using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Historial
{
    /// <summary>Qué hay hoy en un sistema de un ambiente, según el historial.</summary>
    public sealed class EstadoActualDeSistema
    {
        public string Codigo { get; }

        /// <summary>El último despliegue (o reversión) exitoso que lo incluyó; null si no hay ninguno registrado.</summary>
        public Despliegue UltimoExitoso { get; }

        /// <summary>Un intento fallido más reciente que el último exitoso; null si no lo hay.</summary>
        public Despliegue FalloPosterior { get; }

        public bool EsReversion => UltimoExitoso != null && UltimoExitoso.Goc == Despliegue.EtiquetaReversion;

        public EstadoActualDeSistema(string codigo, Despliegue ultimoExitoso, Despliegue falloPosterior)
        {
            Codigo = codigo;
            UltimoExitoso = ultimoExitoso;
            FalloPosterior = falloPosterior;
        }

        /// <summary>Texto corto para mostrar junto al sistema.</summary>
        public string Descripcion()
        {
            var partes = new List<string>();
            if (UltimoExitoso == null)
                partes.Add("Sin despliegues registrados");
            else
                partes.Add($"{(EsReversion ? "Revertido" : "Actual: " + UltimoExitoso.Goc)} · {UltimoExitoso.FechaHora:dd/MM/yyyy HH:mm} · {UltimoExitoso.UsuarioAplicacion}");

            if (FalloPosterior != null)
                partes.Add($"⚠ el último intento falló ({FalloPosterior.Goc}, {FalloPosterior.FechaHora:dd/MM/yyyy HH:mm})");
            return string.Join("  ", partes);
        }
    }

    public static class CalculadorEstadoActual
    {
        /// <summary>
        /// A partir del historial de UN ambiente, el último resultado de cada sistema. Una reversión exitosa cuenta como el
        /// estado actual (deja el sistema como estaba antes de un despliegue anterior).
        /// </summary>
        public static IReadOnlyDictionary<string, EstadoActualDeSistema> Calcular(IEnumerable<Despliegue> historial, IEnumerable<string> codigos)
        {
            var ordenado = (historial ?? Enumerable.Empty<Despliegue>()).OrderByDescending(d => d.FechaHora).ToList();
            var resultado = new Dictionary<string, EstadoActualDeSistema>(StringComparer.OrdinalIgnoreCase);

            foreach (var codigo in (codigos ?? Enumerable.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var delSistema = ordenado.Where(d => d.Sistemas.Any(s => string.Equals(s, codigo, StringComparison.OrdinalIgnoreCase))).ToList();
                var exitoso = delSistema.FirstOrDefault(d => d.Resultado == ResultadoDespliegue.Exitoso);
                var fallo = delSistema.FirstOrDefault(d => d.Resultado == ResultadoDespliegue.Fallido
                                                           && (exitoso == null || d.FechaHora > exitoso.FechaHora));
                resultado[codigo] = new EstadoActualDeSistema(codigo, exitoso, fallo);
            }

            return resultado;
        }
    }
}
