using System;

namespace GocDeployManager.Domain.Abstractions
{
    public enum EstadoBloqueo
    {
        /// <summary>El ambiente es nuestro hasta que se libere el resultado.</summary>
        Adquirido,

        /// <summary>Otro operador está desplegando o revirtiendo en ese ambiente.</summary>
        Ocupado,

        /// <summary>No se pudo verificar (base inaccesible, tabla sin crear...): no se puede garantizar exclusión.</summary>
        NoDisponible,
    }

    /// <summary>Resultado de pedir el ambiente; liberarlo (Dispose) lo devuelve a los demás.</summary>
    public sealed class ResultadoBloqueo : IDisposable
    {
        private Action _liberar;

        public EstadoBloqueo Estado { get; }
        public string Mensaje { get; }

        private ResultadoBloqueo(EstadoBloqueo estado, string mensaje, Action liberar)
        {
            Estado = estado;
            Mensaje = mensaje;
            _liberar = liberar;
        }

        public static ResultadoBloqueo Adquirido(Action liberar) => new ResultadoBloqueo(EstadoBloqueo.Adquirido, null, liberar);
        public static ResultadoBloqueo Ocupado(string mensaje) => new ResultadoBloqueo(EstadoBloqueo.Ocupado, mensaje, null);
        public static ResultadoBloqueo NoDisponible(string mensaje) => new ResultadoBloqueo(EstadoBloqueo.NoDisponible, mensaje, null);

        public void Dispose()
        {
            var liberar = _liberar;
            _liberar = null;
            liberar?.Invoke();
        }
    }

    /// <summary>
    /// Exclusión mutua por ambiente entre todos los operadores: evita que dos personas desplieguen (o reviertan)
    /// al mismo tiempo en el mismo ambiente y se pisen los archivos.
    /// </summary>
    public interface IBloqueoDespliegue
    {
        ResultadoBloqueo Adquirir(string ambiente, string usuarioAplicacion, string equipo);
    }
}
