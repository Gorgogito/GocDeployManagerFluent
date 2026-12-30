using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GocDeployManager.Domain.Entities;
using GocDeployManager.Infrastructure.Notificaciones;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class NotificadoresTests
    {
        private static Despliegue Exitoso() =>
            Despliegue.RegistrarExitoso("ana", "ana.win", "PC-01", "GOC-00123", "feature/GOC-00123", "Producción", new[] { "SIT", "IDI" },
                TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(12), null);

        private static Despliegue Fallido() =>
            Despliegue.RegistrarFallido("ana", "ana.win", "PC-01", "GOC-00123", "feature/GOC-00123", "Producción", new[] { "SIT" },
                TimeSpan.Zero, TimeSpan.Zero, "[SIT] Build (Web): error CS1002", null);

        // ── Correo: servidor SMTP mínimo de verdad, para que SmtpClient haga el envío completo ──

        private sealed class SmtpFalso : IDisposable
        {
            private readonly TcpListener _escucha = new TcpListener(IPAddress.Loopback, 0);
            private readonly Task _tarea;
            public int Puerto => ((IPEndPoint)_escucha.LocalEndpoint).Port;
            public string Remitente, Datos;
            public List<string> Destinatarios { get; } = new List<string>();

            public SmtpFalso()
            {
                _escucha.Start();
                _tarea = Task.Run(Atender);
            }

            private void Atender()
            {
                try
                {
                    using (var cliente = _escucha.AcceptTcpClient())
                    using (var flujo = cliente.GetStream())
                    using (var lector = new StreamReader(flujo, Encoding.ASCII))
                    using (var escritor = new StreamWriter(flujo, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true })
                    {
                        escritor.WriteLine("220 falso ESMTP");
                        string linea;
                        while ((linea = lector.ReadLine()) != null)
                        {
                            if (linea.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase) || linea.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                                escritor.WriteLine("250 falso");
                            else if (linea.StartsWith("MAIL FROM:", StringComparison.OrdinalIgnoreCase)) { Remitente = linea; escritor.WriteLine("250 ok"); }
                            else if (linea.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase)) { Destinatarios.Add(linea); escritor.WriteLine("250 ok"); }
                            else if (linea.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                            {
                                escritor.WriteLine("354 fin con .");
                                var cuerpo = new StringBuilder();
                                while ((linea = lector.ReadLine()) != null && linea != ".")
                                    cuerpo.AppendLine(linea);
                                Datos = cuerpo.ToString();
                                escritor.WriteLine("250 aceptado");
                            }
                            else if (linea.Equals("QUIT", StringComparison.OrdinalIgnoreCase)) { escritor.WriteLine("221 adios"); break; }
                            else escritor.WriteLine("250 ok");
                        }
                    }
                }
                catch (Exception) { /* el cliente cortó */ }
            }

            public void Dispose()
            {
                _escucha.Stop();
                try { _tarea.Wait(2000); } catch (Exception) { }
            }
        }

        /// <summary>Asunto y cuerpo tal como los vería un lector de correo: sin la codificación de transporte.</summary>
        private static (string Asunto, string Cuerpo) Decodificar(string datos)
        {
            var asunto = new StringBuilder();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(datos, @"=\?utf-8\?B\?([^?]+)\?=", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                asunto.Append(Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[1].Value)));

            var separador = datos.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (separador < 0) separador = datos.IndexOf("\n\n", StringComparison.Ordinal);
            var cuerpoBase64 = datos.Substring(separador).Replace("\r", "").Replace("\n", "");
            return (asunto.ToString(), Encoding.UTF8.GetString(Convert.FromBase64String(cuerpoBase64)));
        }

        private static OpcionesCorreo Opciones(int puerto) => new OpcionesCorreo
        {
            Servidor = "127.0.0.1", Puerto = puerto, UsarSsl = false, De = "deploy@empresa.com",
            Para = new[] { "equipo@empresa.com", "jefe@empresa.com" }, SegundosMaximos = 10,
        };

        [Test]
        public void Correo_EnviaElMensajeAlServidorSmtp()
        {
            using (var servidor = new SmtpFalso())
            {
                var r = new NotificadorCorreo(Opciones(servidor.Puerto)).Notificar(Exitoso());

                Assert.That(r.IsSuccess, Is.True, r.Error);
                servidor.Dispose();
                Assert.That(servidor.Remitente, Does.Contain("deploy@empresa.com"));
                Assert.That(servidor.Destinatarios, Has.Count.EqualTo(2));
                var (asunto, cuerpo) = Decodificar(servidor.Datos);
                Assert.That(asunto, Is.EqualTo("[GOC Deploy] Despliegue exitoso: GOC-00123 en Producción"));
                Assert.That(cuerpo, Does.Contain("Ambiente: Producción").And.Contain("Sistemas: SIT, IDI"));
            }
        }

        [Test]
        public void Correo_ElAsuntoYElCuerpoLlevanTildesSinDañarse()
        {
            using (var servidor = new SmtpFalso())
            {
                new NotificadorCorreo(Opciones(servidor.Puerto)).Notificar(Fallido());
                servidor.Dispose();

                // Las tildes viajan codificadas (=?utf-8?...), no como bytes sueltos que un servidor podría romper.
                Assert.That(servidor.Datos, Does.Contain("=?utf-8?"));
                var (asunto, cuerpo) = Decodificar(servidor.Datos);
                Assert.That(asunto, Does.StartWith("[GOC Deploy] Despliegue FALLIDO"));
                Assert.That(cuerpo, Does.Contain("Error: [SIT] Build (Web): error CS1002"));
            }
        }

        [Test]
        public void Correo_SinServidorEscuchando_DevuelveUnErrorClaro_SinLanzar()
        {
            var libre = new TcpListener(IPAddress.Loopback, 0);
            libre.Start();
            var puerto = ((IPEndPoint)libre.LocalEndpoint).Port;
            libre.Stop();

            var r = new NotificadorCorreo(Opciones(puerto)).Notificar(Exitoso());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("No se pudo enviar el correo").And.Contain("127.0.0.1"));
        }

        [TestCase(null, "servidor")]
        [TestCase("", "servidor")]
        public void Correo_SinServidor_NoIntentaEnviar(string servidor, string esperado)
        {
            var o = Opciones(25); o.Servidor = servidor;
            var r = new NotificadorCorreo(o).Notificar(Exitoso());
            Assert.That(r.Error, Does.Contain("Configuración incompleta").And.Contain(esperado));
        }

        [Test]
        public void Correo_Validar_DetectaRemitenteYDestinatariosInvalidos()
        {
            var o = Opciones(25);
            Assert.That(o.Validar(), Is.Null);

            o.De = "no-es-un-correo";
            Assert.That(o.Validar(), Does.Contain("remitente"));

            o = Opciones(25); o.Para = new string[0];
            Assert.That(o.Validar(), Does.Contain("destinatarios"));

            o = Opciones(25); o.Para = new[] { "ok@empresa.com", "roto@" };
            Assert.That(o.Validar(), Does.Contain("roto@"));
        }

        // ── Teams ──

        private sealed class ManejadorFalso : HttpMessageHandler
        {
            public HttpRequestMessage Peticion;
            public string Cuerpo;
            public HttpStatusCode Respuesta = HttpStatusCode.Accepted;
            public Exception Excepcion;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                Cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                if (Excepcion != null) throw Excepcion;
                return new HttpResponseMessage(Respuesta);
            }
        }

        private const string Url = "https://prod-01.westus.logic.azure.com/workflows/abc123/triggers/manual?sig=SECRETO";

        [Test]
        public void Teams_EnviaUnaTarjetaAdaptableConLosDatos()
        {
            var manejador = new ManejadorFalso();

            var r = new NotificadorTeams(Url, manejador: manejador).Notificar(Exitoso());

            Assert.That(r.IsSuccess, Is.True, r.Error);
            Assert.That(manejador.Peticion.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(manejador.Peticion.RequestUri.ToString(), Is.EqualTo(Url));
            using (var doc = JsonDocument.Parse(manejador.Cuerpo))
            {
                var raiz = doc.RootElement;
                Assert.That(raiz.GetProperty("type").GetString(), Is.EqualTo("message"));
                var adjunto = raiz.GetProperty("attachments")[0];
                Assert.That(adjunto.GetProperty("contentType").GetString(), Is.EqualTo("application/vnd.microsoft.card.adaptive"));
                var cuerpo = adjunto.GetProperty("content").GetProperty("body");
                Assert.That(cuerpo[0].GetProperty("text").GetString(), Is.EqualTo("Despliegue exitoso: GOC-00123 en Producción"));
                Assert.That(cuerpo[0].GetProperty("color").GetString(), Is.EqualTo("Good"));
                Assert.That(cuerpo[1].GetProperty("facts").GetArrayLength(), Is.GreaterThan(5));
            }
        }

        [Test]
        public void Teams_UnFalloSeMarcaConColorDeAtencion_YLlevaElError()
        {
            var manejador = new ManejadorFalso();

            new NotificadorTeams(Url, manejador: manejador).Notificar(Fallido());

            using (var doc = JsonDocument.Parse(manejador.Cuerpo))
            {
                var cuerpo = doc.RootElement.GetProperty("attachments")[0].GetProperty("content").GetProperty("body");
                Assert.That(cuerpo[0].GetProperty("color").GetString(), Is.EqualTo("Attention"));
                Assert.That(manejador.Cuerpo, Does.Contain("error CS1002"));
            }
        }

        [Test]
        public void Teams_UnaRespuestaDeError_SeInforma()
        {
            var manejador = new ManejadorFalso { Respuesta = HttpStatusCode.BadRequest };

            var r = new NotificadorTeams(Url, manejador: manejador).Notificar(Exitoso());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("400"));
        }

        [Test]
        public void Teams_ElErrorDeRedNuncaMuestraLaUrlDelWebhook()
        {
            var manejador = new ManejadorFalso { Excepcion = new HttpRequestException("No se puede conectar a " + Url) };

            var r = new NotificadorTeams(Url, manejador: manejador).Notificar(Exitoso());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Not.Contain("SECRETO").And.Not.Contain("abc123"));
            Assert.That(r.Error, Does.Contain("(webhook)"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("http://servidor/webhook")]
        [TestCase("no es una url")]
        public void Teams_UrlInvalida_NoSeEnvia(string url)
        {
            var manejador = new ManejadorFalso();

            var r = new NotificadorTeams(url, manejador: manejador).Notificar(Exitoso());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("Configuración incompleta"));
            Assert.That(manejador.Peticion, Is.Null);
        }
    }
}
