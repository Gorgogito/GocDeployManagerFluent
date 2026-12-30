using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Domain.Notificaciones
{
    /// <summary>Texto de los avisos, común a todos los canales. Nunca incluye credenciales ni el detalle completo del error.</summary>
    public static class FormatoDeNotificacion
    {
        private const int MaximoError = 600;

        public static bool EsReversion(Despliegue d) => d.Goc == Despliegue.EtiquetaReversion;
        public static bool Exitoso(Despliegue d) => d.Resultado == ResultadoDespliegue.Exitoso;

        public static string Titulo(Despliegue d)
        {
            var que = EsReversion(d) ? "Reversión" : "Despliegue";
            var estado = Exitoso(d) ? (EsReversion(d) ? "exitosa" : "exitoso") : (EsReversion(d) ? "FALLIDA" : "FALLIDO");
            var origen = EsReversion(d) ? string.Join(", ", d.Sistemas) : d.Goc;
            return $"{que} {estado}: {origen} en {d.Ambiente}";
        }

        public static string Asunto(Despliegue d) => "[GOC Deploy] " + Titulo(d);

        public static IReadOnlyList<KeyValuePair<string, string>> Datos(Despliegue d)
        {
            var datos = new List<KeyValuePair<string, string>>();
            void Agregar(string etiqueta, string valor)
            {
                if (!string.IsNullOrWhiteSpace(valor)) datos.Add(new KeyValuePair<string, string>(etiqueta, valor));
            }

            Agregar("Resultado", Exitoso(d) ? "Exitoso" : "FALLIDO");
            Agregar("Origen", string.Equals(d.Goc, d.Rama, StringComparison.OrdinalIgnoreCase) ? d.Goc : $"{d.Goc} ({d.Rama})");
            Agregar("Ambiente", d.Ambiente);
            Agregar("Sistemas", string.Join(", ", d.Sistemas));
            Agregar("Usuario", d.UsuarioAplicacion);
            Agregar("Equipo", d.Equipo);
            Agregar("Fecha", d.FechaHora.ToString("dd/MM/yyyy HH:mm:ss"));
            Agregar("Duración", $"compilación {d.TiempoCompilacion:hh\\:mm\\:ss}, despliegue {d.TiempoDespliegue:hh\\:mm\\:ss}");
            Agregar("Observaciones", Enmascarar(d.Observaciones));
            if (!Exitoso(d)) Agregar("Error", ResumenError(d.Errores));
            return datos;
        }

        public static string Cuerpo(Despliegue d)
        {
            var texto = new StringBuilder();
            texto.AppendLine(Titulo(d)).AppendLine();
            foreach (var par in Datos(d))
                texto.AppendLine($"{par.Key}: {par.Value}");
            texto.AppendLine().AppendLine("Detalle completo en la pantalla Historial de GocDeployManager.");
            return texto.ToString();
        }

        /// <summary>Primera línea del error, sin credenciales y acotada: el detalle completo queda solo en el historial.</summary>
        public static string ResumenError(string error)
        {
            if (string.IsNullOrWhiteSpace(error)) return null;
            var linea = Enmascarar(error.Split('\r', '\n').First(l => !string.IsNullOrWhiteSpace(l)).Trim());
            return linea.Length <= MaximoError ? linea : linea.Substring(0, MaximoError) + "…";
        }

        /// <summary>Quita contraseñas que pudieran venir en una URL (https://usuario:clave@host) o en una cadena de conexión.</summary>
        public static string Enmascarar(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            texto = Regex.Replace(texto, @"(://[^/\s:@]+:)[^@\s/]+@", "$1********@");
            return Regex.Replace(texto, @"(Password|Pwd)\s*=\s*[^;\s]*", "$1=********", RegexOptions.IgnoreCase);
        }
    }
}
