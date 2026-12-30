using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Notificaciones
{
    /// <summary>Qué despliegues merecen un aviso: todos o solo los fallidos, y de qué ambientes (vacío = todos).</summary>
    public sealed class PoliticaDeNotificacion
    {
        private readonly bool _soloFallos;
        private readonly HashSet<string> _ambientes;

        public PoliticaDeNotificacion(bool soloFallos, IEnumerable<string> ambientes)
        {
            _soloFallos = soloFallos;
            // Mismo criterio que los ambientes críticos: sin tildes ni mayúsculas.
            _ambientes = new HashSet<string>(
                (ambientes ?? Enumerable.Empty<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(AmbientesCriticos.Normalizar),
                StringComparer.Ordinal);
        }

        public bool Corresponde(Despliegue d)
        {
            if (_soloFallos && d.Resultado == ResultadoDespliegue.Exitoso) return false;
            return _ambientes.Count == 0 || _ambientes.Contains(AmbientesCriticos.Normalizar(d.Ambiente));
        }
    }
}
