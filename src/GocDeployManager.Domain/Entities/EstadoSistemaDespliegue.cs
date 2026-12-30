namespace GocDeployManager.Domain.Entities
{
    /// <summary>En qué punto del despliegue está un sistema (para el indicador por sistema de la pantalla).</summary>
    public enum EstadoSistemaDespliegue
    {
        Pendiente,
        Validando,
        Clonando,
        Compilando,
        /// <summary>Compilado y a la espera de que terminen los demás sistemas.</summary>
        Preparado,
        Respaldando,
        Copiando,
        Desplegado,
        Fallido,
        /// <summary>Se copió y luego se devolvió a su estado anterior.</summary>
        Revertido,
        /// <summary>Quedó modificado y no se pudo revertir: requiere intervención manual.</summary>
        SinRevertir,
    }
}
