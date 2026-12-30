using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using GocDeployManager.Domain.Notificaciones;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Infrastructure.Notificaciones
{
    /// <summary>
    /// Aviso a un canal de Microsoft Teams mediante un webhook (flujo de Power Automate «Cuando se recibe una solicitud de
    /// webhook de Teams» o conector entrante). Envía una tarjeta adaptable. La URL del webhook es un secreto: quien la tiene
    /// puede escribir en el canal, así que nunca se muestra ni se registra completa.
    /// </summary>
    public sealed class NotificadorTeams : INotificadorDespliegue
    {
        private readonly string _url;
        private readonly HttpMessageHandler _manejador;
        private readonly TimeSpan _tiempoMaximo;

        public NotificadorTeams(string urlWebhook, TimeSpan? tiempoMaximo = null, HttpMessageHandler manejador = null)
        {
            _url = urlWebhook;
            _manejador = manejador;
            _tiempoMaximo = tiempoMaximo ?? TimeSpan.FromSeconds(20);
        }

        public string Nombre => "Teams";

        /// <summary>Null si la URL es utilizable.</summary>
        public static string ValidarUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "falta la URL del webhook (Notificaciones:Teams:WebhookUrl).";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                return "la URL del webhook debe ser https.";
            return null;
        }

        public Result Notificar(Despliegue despliegue)
        {
            Guard.ContraNulo(despliegue, nameof(despliegue));
            var problema = ValidarUrl(_url);
            if (problema != null)
                return Result.Fail("Configuración incompleta: " + problema);

            try
            {
                var json = JsonSerializer.Serialize(CrearTarjeta(despliegue));
                using (var cliente = _manejador != null ? new HttpClient(_manejador, disposeHandler: false) : new HttpClient())
                {
                    cliente.Timeout = _tiempoMaximo;
                    using (var contenido = new StringContent(json, Encoding.UTF8, "application/json"))
                    {
                        var respuesta = cliente.PostAsync(_url, contenido).GetAwaiter().GetResult();
                        if (!respuesta.IsSuccessStatusCode)
                            return Result.Fail($"Teams respondió {(int)respuesta.StatusCode} {respuesta.ReasonPhrase}.");
                    }
                }

                return Result.Ok();
            }
            catch (Exception ex)
            {
                // El mensaje de HttpRequestException puede incluir la URL: se enmascara, es un secreto.
                return Result.Fail($"No se pudo enviar a Teams: {Ocultar(ex.Message)}", ex);
            }
        }

        private string Ocultar(string texto) =>
            string.IsNullOrEmpty(_url) ? texto : texto.Replace(_url, "(webhook)");

        internal static object CrearTarjeta(Despliegue d)
        {
            var exito = FormatoDeNotificacion.Exitoso(d);
            var cuerpo = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["type"] = "TextBlock", ["text"] = FormatoDeNotificacion.Titulo(d), ["weight"] = "Bolder", ["size"] = "Medium",
                    ["wrap"] = true, ["color"] = exito ? "Good" : "Attention",
                },
                new Dictionary<string, object>
                {
                    ["type"] = "FactSet",
                    ["facts"] = FormatoDeNotificacion.Datos(d)
                        .Select(par => new Dictionary<string, object> { ["title"] = par.Key + ":", ["value"] = par.Value })
                        .ToList(),
                },
            };

            return new Dictionary<string, object>
            {
                ["type"] = "message",
                ["attachments"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["contentType"] = "application/vnd.microsoft.card.adaptive",
                        ["content"] = new Dictionary<string, object>
                        {
                            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
                            ["type"] = "AdaptiveCard",
                            ["version"] = "1.4",
                            ["body"] = cuerpo,
                        },
                    },
                },
            };
        }
    }
}
