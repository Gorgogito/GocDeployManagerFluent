using System;
using GocDeployManager.Common;

namespace GocDeployManager.Domain.Entities
{
    /// <summary>
    /// Copia del contenido de la carpeta de un sistema en un ambiente, tomada justo antes de
    /// que un despliegue la reemplace. Restaurarla deja el ambiente como estaba antes de ese despliegue.
    /// </summary>
    public sealed class Respaldo
    {
        public string Id { get; }
        public DateTime FechaHora { get; }
        public string Ambiente { get; }
        public string SistemaCodigo { get; }

        /// <summary>Carpeta del ambiente que se respaldó (y a la que se restaura).</summary>
        public string RutaDestino { get; }

        /// <summary>El GOC, rama o etiqueta cuyo despliegue está a punto de reemplazar este contenido.</summary>
        public string Referencia { get; }
        public string UsuarioAplicacion { get; }
        public int Archivos { get; }
        public long Bytes { get; }

        /// <summary>Archivo ZIP con el contenido (lo asigna el almacén).</summary>
        public string RutaArchivo { get; }

        public Respaldo(
            string id, DateTime fechaHora, string ambiente, string sistemaCodigo, string rutaDestino,
            string referencia, string usuarioAplicacion, int archivos, long bytes, string rutaArchivo)
        {
            Id = Guard.ContraNuloOVacio(id, nameof(id));
            FechaHora = fechaHora;
            Ambiente = Guard.ContraNuloOVacio(ambiente, nameof(ambiente));
            SistemaCodigo = Guard.ContraNuloOVacio(sistemaCodigo, nameof(sistemaCodigo));
            RutaDestino = Guard.ContraNuloOVacio(rutaDestino, nameof(rutaDestino));
            Referencia = referencia ?? string.Empty;
            UsuarioAplicacion = usuarioAplicacion ?? string.Empty;
            Archivos = archivos;
            Bytes = bytes;
            RutaArchivo = rutaArchivo ?? string.Empty;
        }
    }
}
