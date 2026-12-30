using System.Collections.Generic;

namespace GocDeployManager.Domain.Abstractions
{
    /// <summary>
    /// Patrones de archivos que nunca se sobrescriben si ya existen en destino (p. ej. "web.config") —
    /// automatiza lo que antes se hacía excluyendo "web.config" a mano antes de desplegar.
    /// Son compartidos por todos los operadores (viven en la base de datos).
    /// </summary>
    public interface IExclusionRulesRepository
    {
        IReadOnlyList<string> ObtenerPatrones();

        /// <summary>Reemplaza la lista completa, conservando el orden dado.</summary>
        void Guardar(IReadOnlyList<string> patrones);
    }
}
