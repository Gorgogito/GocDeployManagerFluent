using System;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Text;
using GocDeployManager.Domain.Notificaciones;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Infrastructure.Notificaciones
{
    /// <summary>Aviso por correo SMTP en texto plano.</summary>
    public sealed class NotificadorCorreo : INotificadorDespliegue
    {
        private readonly OpcionesCorreo _opciones;

        public NotificadorCorreo(OpcionesCorreo opciones)
        {
            _opciones = Guard.ContraNulo(opciones, nameof(opciones));
        }

        public string Nombre => "Correo";

        public Result Notificar(Despliegue despliegue)
        {
            Guard.ContraNulo(despliegue, nameof(despliegue));
            var problema = _opciones.Validar();
            if (problema != null)
                return Result.Fail("Configuración incompleta: " + problema);

            try
            {
                using (var mensaje = new MailMessage())
                {
                    mensaje.From = new MailAddress(_opciones.De);
                    foreach (var para in _opciones.Para)
                        mensaje.To.Add(new MailAddress(para));
                    mensaje.Subject = FormatoDeNotificacion.Asunto(despliegue);
                    mensaje.SubjectEncoding = Encoding.UTF8;
                    mensaje.Body = FormatoDeNotificacion.Cuerpo(despliegue);
                    mensaje.BodyEncoding = Encoding.UTF8;
                    mensaje.IsBodyHtml = false;
                    if (!FormatoDeNotificacion.Exitoso(despliegue))
                        mensaje.Priority = MailPriority.High;

#pragma warning disable SYSLIB0014 // SmtpClient es suficiente para un aviso por relay; evita una dependencia externa.
                    using (var cliente = new SmtpClient(_opciones.Servidor, _opciones.Puerto))
#pragma warning restore SYSLIB0014
                    {
                        cliente.EnableSsl = _opciones.UsarSsl;
                        cliente.Timeout = Math.Max(1, _opciones.SegundosMaximos) * 1000;
                        if (string.IsNullOrWhiteSpace(_opciones.Usuario))
                            cliente.UseDefaultCredentials = true;
                        else
                            cliente.Credentials = new NetworkCredential(_opciones.Usuario, _opciones.Contrasena);

                        cliente.Send(mensaje);
                    }
                }

                return Result.Ok();
            }
            catch (Exception ex)
            {
                // El mensaje de SmtpException suele ser genérico; la causa está en la excepción interna.
                var causa = ex.InnerException != null ? $"{ex.Message} ({ex.InnerException.Message})" : ex.Message;
                return Result.Fail($"No se pudo enviar el correo a {_opciones.Servidor}:{_opciones.Puerto}: {causa}", ex);
            }
        }
    }
}
