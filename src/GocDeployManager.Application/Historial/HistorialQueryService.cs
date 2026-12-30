using System;
using System.Collections.Generic;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Historial
{
    /// <summary>
    /// Consulta del historial de despliegues (pantalla "Historial", sección 10)
    /// — accesible también para el rol Consulta, de solo lectura.
    /// </summary>
    public sealed class HistorialQueryService
    {
        private readonly IDeployHistoryRepository _historial;

        public HistorialQueryService(IDeployHistoryRepository historial)
        {
            _historial = Guard.ContraNulo(historial, nameof(historial));
        }

        /// <summary>Último estado conocido de cada sistema en un ambiente (últimos 180 días de historial).</summary>
        public IReadOnlyDictionary<string, EstadoActualDeSistema> EstadoActual(string ambiente, IEnumerable<string> codigosSistema) =>
            CalculadorEstadoActual.Calcular(
                _historial.Buscar(new FiltroHistorial { Ambiente = ambiente, FechaDesde = DateTime.Now.AddDays(-180) }),
                codigosSistema);

        public IReadOnlyList<Despliegue> Buscar(FiltroHistorial filtro) =>
            _historial.Buscar(filtro ?? new FiltroHistorial());
    }
}
