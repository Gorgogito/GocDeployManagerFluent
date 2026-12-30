using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;

namespace GocDeployManager.Infrastructure.Notificaciones
{
    public sealed class OpcionesCorreo
    {
        public string Servidor { get; set; }
        public int Puerto { get; set; } = 587;
        public bool UsarSsl { get; set; } = true;

        /// <summary>Vacío = sin usuario: se usan las credenciales de Windows de quien ejecuta (relay interno / Exchange integrado).</summary>
        public string Usuario { get; set; }
        public string Contrasena { get; set; }
        public string De { get; set; }
        public IReadOnlyList<string> Para { get; set; } = Array.Empty<string>();
        public int SegundosMaximos { get; set; } = 20;

        /// <summary>Null si la configuración es utilizable; si no, qué falta.</summary>
        public string Validar()
        {
            if (string.IsNullOrWhiteSpace(Servidor)) return "falta el servidor SMTP (Notificaciones:Correo:Servidor).";
            if (Puerto < 1 || Puerto > 65535) return "el puerto SMTP no es válido.";
            if (!DireccionValida(De)) return "el remitente (Notificaciones:Correo:De) no es una dirección de correo válida.";
            if (Para == null || Para.Count == 0) return "no hay destinatarios (Notificaciones:Correo:Para).";
            var mala = Para.FirstOrDefault(p => !DireccionValida(p));
            return mala != null ? $"el destinatario '{mala}' no es una dirección de correo válida." : null;
        }

        private static bool DireccionValida(string direccion)
        {
            if (string.IsNullOrWhiteSpace(direccion)) return false;
            try { return new MailAddress(direccion).Address == direccion.Trim(); }
            catch (FormatException) { return false; }
        }
    }
}
