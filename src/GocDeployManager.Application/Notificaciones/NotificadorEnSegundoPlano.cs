using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Notificaciones
{
    /// <summary>
    /// Entrega el aviso sin hacer esperar a quien llama: un servidor de correo lento no debe retener el bloqueo del
    /// ambiente ni la pantalla. El resultado del envío solo se registra. <see cref="Esperar"/> permite dar un margen
    /// al cerrar la aplicación para no perder avisos pendientes.
    /// </summary>
    public sealed class NotificadorEnSegundoPlano : INotificadorDespliegue
    {
        private readonly INotificadorDespliegue _interno;
        private readonly IAppLogger _logger;
        private readonly ConcurrentDictionary<Task, byte> _pendientes = new ConcurrentDictionary<Task, byte>();

        public NotificadorEnSegundoPlano(INotificadorDespliegue interno, IAppLogger logger)
        {
            _interno = Guard.ContraNulo(interno, nameof(interno));
            _logger = Guard.ContraNulo(logger, nameof(logger));
        }

        public string Nombre => _interno.Nombre;

        public Result Notificar(Despliegue despliegue)
        {
            Guard.ContraNulo(despliegue, nameof(despliegue));
            var tarea = Task.Run(() =>
            {
                try
                {
                    var r = _interno.Notificar(despliegue);
                    if (r.IsFailure) _logger.Warn($"Aviso no entregado: {r.Error}");
                }
                catch (Exception ex)
                {
                    _logger.Error("Error inesperado al enviar un aviso.", ex);
                }
            });
            _pendientes[tarea] = 0;
            tarea.ContinueWith(t => _pendientes.TryRemove(t, out _), TaskScheduler.Default);
            return Result.Ok();
        }

        /// <summary>Espera, como máximo <paramref name="maximo"/>, a que terminen los avisos en curso. Devuelve true si no queda ninguno.</summary>
        public bool Esperar(TimeSpan maximo)
        {
            var tareas = _pendientes.Keys.ToArray();
            return tareas.Length == 0 || Task.WaitAll(tareas, maximo);
        }
    }
}
