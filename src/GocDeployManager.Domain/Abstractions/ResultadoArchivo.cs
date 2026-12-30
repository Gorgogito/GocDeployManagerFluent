namespace GocDeployManager.Domain.Abstractions
{
    /// <summary>Qué pasó con un archivo al copiar un despliegue.</summary>
    public enum ResultadoArchivo
    {
        /// <summary>Se escribió en el destino (nuevo o distinto).</summary>
        Copiado,

        /// <summary>Coincide con una regla de exclusión y ya existía en el destino: no se toca.</summary>
        Protegido,

        /// <summary>El destino ya tiene exactamente el mismo contenido: no se reescribe.</summary>
        SinCambios,
    }
}
