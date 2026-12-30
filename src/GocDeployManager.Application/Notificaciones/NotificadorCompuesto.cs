using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using GocDeployManager.Domain.Notificaciones;

namespace GocDeployManager.Application.Notificaciones
{
    /// <summary>
    /// Envía el aviso por todos los canales habilitados si la política lo pide. Un canal que falla (o que lanza una
    /// excepción) no impide que los demás avisen; los errores se juntan en un solo resultado y se registran.
    /// </summary>
    public sealed class NotificadorCompuesto : INotificadorDespliegue
    {
        private readonly IReadOnlyList<INotificadorDespliegue> _canales;
        private readonly PoliticaDeNotificacion _politica;
        private readonly IAppLogger _logger;

        public NotificadorCompuesto(IEnumerable<INotificadorDespliegue> canales, PoliticaDeNotificacion politica, IAppLogger logger)
        {
            _canales = Guard.ContraNulo(canales, nameof(canales)).ToList();
            _politica = Guard.ContraNulo(politica, nameof(politica));
            _logger = Guard.ContraNulo(logger, nameof(logger));
        }

        public string Nombre => string.Join(" y ", _canales.Select(c => c.Nombre));
        public bool HayCanales => _canales.Count > 0;

        public Result Notificar(Despliegue despliegue)
        {
            Guard.ContraNulo(despliegue, nameof(despliegue));
            if (!_politica.Corresponde(despliegue))
                return Result.Ok();
            return Enviar(despliegue);
        }

        /// <summary>Envía sin consultar la política (mensaje de prueba).</summary>
        public Result Enviar(Despliegue despliegue)
        {
            var errores = new List<string>();
            foreach (var canal in _canales)
            {
                try
                {
                    var r = canal.Notificar(despliegue);
                    if (r.IsFailure)
                    {
                        errores.Add($"{canal.Nombre}: {r.Error}");
                        _logger.Warn($"No se pudo avisar por {canal.Nombre}: {r.Error}");
                    }
                    else
                    {
                        _logger.Info($"Aviso enviado por {canal.Nombre}: {FormatoDeNotificacion.Titulo(despliegue)}");
                    }
                }
                catch (Exception ex)
                {
                    errores.Add($"{canal.Nombre}: {ex.Message}");
                    _logger.Error($"Error al avisar por {canal.Nombre}.", ex);
                }
            }

            return errores.Count == 0 ? Result.Ok() : Result.Fail(string.Join(" | ", errores));
        }
    }
}
