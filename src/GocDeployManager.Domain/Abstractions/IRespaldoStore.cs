using System.Collections.Generic;
using GocDeployManager.Common;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Domain.Abstractions
{
    /// <summary>Almacén de respaldos de las carpetas de destino, tomados antes de cada despliegue.</summary>
    public interface IRespaldoStore
    {
        /// <summary>
        /// Respalda el contenido actual de <paramref name="rutaDestino"/>. Devuelve éxito con valor
        /// <c>null</c> si no hay nada que respaldar (la carpeta no existe o está vacía: primer despliegue).
        /// </summary>
        Result<Respaldo> Crear(string ambiente, string sistemaCodigo, string rutaDestino, string referencia, string usuarioAplicacion);

        /// <summary>Respaldos existentes, del más reciente al más antiguo; los filtros son opcionales.</summary>
        IReadOnlyList<Respaldo> Listar(string ambiente = null, string sistemaCodigo = null);

        /// <summary>Descomprime el respaldo en una carpeta (se crea si no existe).</summary>
        Result ExtraerA(Respaldo respaldo, string carpeta);

        /// <summary>Elimina los respaldos más antiguos de un ambiente y sistema; conserva los <paramref name="conservar"/> más recientes.</summary>
        void Depurar(string ambiente, string sistemaCodigo, int conservar);
    }
}
