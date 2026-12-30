using GocDeployManager.Common;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Domain.Abstractions
{
    /// <summary>
    /// Avisa por un canal externo (correo, Teams...) de que terminó un despliegue o una reversión. Nunca debe afectar al
    /// despliegue: un fallo al avisar se devuelve como <see cref="Result"/> fallido y quien llama solo lo registra.
    /// </summary>
    public interface INotificadorDespliegue
    {
        /// <summary>Nombre del canal para mensajes y registros (p. ej. "Correo").</summary>
        string Nombre { get; }

        Result Notificar(Despliegue despliegue);
    }
}
