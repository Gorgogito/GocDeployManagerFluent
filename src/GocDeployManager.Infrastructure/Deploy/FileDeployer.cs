using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;

namespace GocDeployManager.Infrastructure.Deploy
{
    /// <summary>
    /// Reproduce el "del *.* /s /f /q" + "xcopy /E /R /Y" que hacen hoy los despliegue.bat (espejo del origen hacia el
    /// destino), pero nunca sobrescribe ni elimina un archivo de destino que coincida con un patrón de exclusión
    /// (ej. "web.config").
    /// <para>
    /// Con <c>soloCambios</c> (por defecto) los archivos que ya están idénticos en el destino no se reescriben: se ahorra
    /// tiempo en carpetas de red y no se tocan archivos en uso (p. ej. por IIS) que no cambiaron.
    /// El resultado en disco es el mismo que con la copia completa.
    /// </para>
    /// </summary>
    public sealed class FileDeployer : IFileDeployer
    {
        private readonly bool _soloCambios;

        public FileDeployer(bool soloCambios = true)
        {
            _soloCambios = soloCambios;
        }

        public Result Copiar(string rutaOrigen, string rutaDestino, IReadOnlyList<string> patronesExclusion, Action<string, ResultadoArchivo> onArchivo = null)
        {
            Guard.ContraNuloOVacio(rutaOrigen, nameof(rutaOrigen));
            Guard.ContraNuloOVacio(rutaDestino, nameof(rutaDestino));
            patronesExclusion = patronesExclusion ?? new List<string>();

            if (!Directory.Exists(rutaOrigen))
                return Result.Fail($"La carpeta origen '{rutaOrigen}' no existe.");

            try
            {
                Directory.CreateDirectory(rutaDestino);
                SincronizarDirectorio(new DirectoryInfo(rutaOrigen), new DirectoryInfo(rutaDestino), patronesExclusion, onArchivo);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail($"Falló la copia hacia '{rutaDestino}': {ex.Message}", ex);
            }
        }

        private void SincronizarDirectorio(DirectoryInfo origen, DirectoryInfo destino, IReadOnlyList<string> patronesExclusion, Action<string, ResultadoArchivo> onArchivo)
        {
            var archivosOrigen = origen.GetFiles();
            var nombresArchivosOrigen = new HashSet<string>(archivosOrigen.Select(a => a.Name), StringComparer.OrdinalIgnoreCase);

            foreach (var archivo in archivosOrigen)
            {
                var rutaDestinoArchivo = Path.Combine(destino.FullName, archivo.Name);
                var existente = new FileInfo(rutaDestinoArchivo);

                if (EstaExcluido(archivo.Name, patronesExclusion) && existente.Exists)
                {
                    onArchivo?.Invoke(archivo.Name, ResultadoArchivo.Protegido); // ya existe y está protegido: nunca se pisa
                    continue;
                }

                if (_soloCambios && existente.Exists && SonIguales(archivo, existente))
                {
                    onArchivo?.Invoke(archivo.Name, ResultadoArchivo.SinCambios);
                    continue;
                }

                archivo.CopyTo(rutaDestinoArchivo, overwrite: true);
                onArchivo?.Invoke(archivo.Name, ResultadoArchivo.Copiado);
            }

            if (destino.Exists)
            {
                foreach (var archivoDestino in destino.GetFiles())
                {
                    if (nombresArchivosOrigen.Contains(archivoDestino.Name))
                        continue;
                    if (EstaExcluido(archivoDestino.Name, patronesExclusion))
                        continue;

                    archivoDestino.Delete();
                }
            }

            var carpetasOrigen = origen.GetDirectories();
            var nombresCarpetasOrigen = new HashSet<string>(carpetasOrigen.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);

            foreach (var subcarpeta in carpetasOrigen)
            {
                var destinoSubcarpeta = destino.CreateSubdirectory(subcarpeta.Name);
                SincronizarDirectorio(subcarpeta, destinoSubcarpeta, patronesExclusion, onArchivo);
            }

            if (destino.Exists)
            {
                foreach (var carpetaDestino in destino.GetDirectories())
                {
                    if (!nombresCarpetasOrigen.Contains(carpetaDestino.Name))
                        carpetaDestino.Delete(recursive: true);
                }
            }
        }

        /// <summary>
        /// Distinto tamaño: distintos. Mismo tamaño: se comparan los bytes. La fecha de modificación no se usa como atajo:
        /// dos versiones escritas en el mismo instante (la fecha tiene un grano de milisegundos) o una red que redondea
        /// fechas harían saltarse un cambio real, y un despliegue nunca debe dejar un archivo viejo.
        /// </summary>
        private static bool SonIguales(FileInfo origen, FileInfo destino)
        {
            if (origen.Length != destino.Length)
                return false;
            return TienenElMismoContenido(origen.FullName, destino.FullName);
        }

        private static bool TienenElMismoContenido(string rutaA, string rutaB)
        {
            const int Bloque = 81920;
            using (var a = new FileStream(rutaA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, Bloque))
            using (var b = new FileStream(rutaB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, Bloque))
            {
                var bufferA = new byte[Bloque];
                var bufferB = new byte[Bloque];
                while (true)
                {
                    var leidosA = LeerBloque(a, bufferA);
                    var leidosB = LeerBloque(b, bufferB);
                    if (leidosA != leidosB)
                        return false;
                    if (leidosA == 0)
                        return true;
                    for (var i = 0; i < leidosA; i++)
                        if (bufferA[i] != bufferB[i])
                            return false;
                }
            }
        }

        private static int LeerBloque(Stream flujo, byte[] buffer)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var leidos = flujo.Read(buffer, total, buffer.Length - total);
                if (leidos == 0)
                    break;
                total += leidos;
            }
            return total;
        }

        private static bool EstaExcluido(string nombreArchivo, IReadOnlyList<string> patrones) =>
            patrones.Any(patron => CoincideConComodin(nombreArchivo, patron));

        private static bool CoincideConComodin(string texto, string patron)
        {
            var patronRegex = "^" + Regex.Escape(patron).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(texto, patronRegex, RegexOptions.IgnoreCase);
        }
    }
}
