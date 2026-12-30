using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Infrastructure.Deploy
{
    /// <summary>
    /// Guarda cada respaldo como <c>{raíz}\{ambiente}\{sistema}\{fecha}.zip</c> más un
    /// <c>{fecha}.json</c> que lo describe. No usa la base de datos: el esquema lo administra un DBA
    /// y los respaldos son archivos que pueden revisarse o copiarse a mano.
    /// </summary>
    public sealed class ZipRespaldoStore : IRespaldoStore
    {
        private sealed class Manifiesto
        {
            public string Id { get; set; }
            public DateTime FechaHora { get; set; }
            public string Ambiente { get; set; }
            public string SistemaCodigo { get; set; }
            public string RutaDestino { get; set; }
            public string Referencia { get; set; }
            public string UsuarioAplicacion { get; set; }
            public int Archivos { get; set; }
            public long Bytes { get; set; }
        }

        private static readonly JsonSerializerOptions OpcionesJson = new JsonSerializerOptions { WriteIndented = true };

        private readonly string _raiz;

        public ZipRespaldoStore(string rutaRaiz)
        {
            _raiz = Guard.ContraNuloOVacio(rutaRaiz, nameof(rutaRaiz));
        }

        public Result<Respaldo> Crear(string ambiente, string sistemaCodigo, string rutaDestino, string referencia, string usuarioAplicacion)
        {
            Guard.ContraNuloOVacio(ambiente, nameof(ambiente));
            Guard.ContraNuloOVacio(sistemaCodigo, nameof(sistemaCodigo));
            Guard.ContraNuloOVacio(rutaDestino, nameof(rutaDestino));

            string temporal = null;
            try
            {
                if (!Directory.Exists(rutaDestino))
                    return Result.Ok<Respaldo>(null);

                var archivos = new DirectoryInfo(rutaDestino).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                if (archivos.Count == 0)
                    return Result.Ok<Respaldo>(null);

                var ahora = DateTime.Now;
                var id = ahora.ToString("yyyyMMdd-HHmmss-fff");
                var carpeta = CarpetaDe(ambiente, sistemaCodigo);
                Directory.CreateDirectory(carpeta);

                var rutaZip = Path.Combine(carpeta, id + ".zip");
                temporal = rutaZip + ".tmp";
                ZipFile.CreateFromDirectory(rutaDestino, temporal, CompressionLevel.Optimal, includeBaseDirectory: false);
                File.Move(temporal, rutaZip);
                temporal = null;

                var respaldo = new Respaldo(id, ahora, ambiente, sistemaCodigo, rutaDestino, referencia, usuarioAplicacion,
                    archivos.Count, archivos.Sum(a => a.Length), rutaZip);

                // El manifiesto se escribe al final: un ZIP sin manifiesto no aparece en la lista.
                File.WriteAllText(Path.ChangeExtension(rutaZip, ".json"), JsonSerializer.Serialize(new Manifiesto
                {
                    Id = id, FechaHora = ahora, Ambiente = ambiente, SistemaCodigo = sistemaCodigo, RutaDestino = rutaDestino,
                    Referencia = referencia, UsuarioAplicacion = usuarioAplicacion, Archivos = respaldo.Archivos, Bytes = respaldo.Bytes,
                }, OpcionesJson));

                return Result.Ok(respaldo);
            }
            catch (Exception ex)
            {
                return Result.Fail<Respaldo>($"No se pudo respaldar '{rutaDestino}': {ex.Message}", ex);
            }
            finally
            {
                if (temporal != null && File.Exists(temporal))
                    TryEliminar(temporal);
            }
        }

        public IReadOnlyList<Respaldo> Listar(string ambiente = null, string sistemaCodigo = null)
        {
            var carpeta = _raiz;
            if (!string.IsNullOrWhiteSpace(ambiente))
                carpeta = Path.Combine(carpeta, Seguro(ambiente));
            if (!string.IsNullOrWhiteSpace(ambiente) && !string.IsNullOrWhiteSpace(sistemaCodigo))
                carpeta = Path.Combine(carpeta, Seguro(sistemaCodigo));

            var lista = new List<Respaldo>();
            if (!Directory.Exists(carpeta))
                return lista;

            foreach (var json in Directory.EnumerateFiles(carpeta, "*.json", SearchOption.AllDirectories))
            {
                var zip = Path.ChangeExtension(json, ".zip");
                if (!File.Exists(zip))
                    continue;

                try
                {
                    var m = JsonSerializer.Deserialize<Manifiesto>(File.ReadAllText(json));
                    if (m == null) continue;
                    if (!string.IsNullOrWhiteSpace(sistemaCodigo) && !string.Equals(m.SistemaCodigo, sistemaCodigo, StringComparison.OrdinalIgnoreCase))
                        continue;

                    lista.Add(new Respaldo(m.Id, m.FechaHora, m.Ambiente, m.SistemaCodigo, m.RutaDestino,
                        m.Referencia, m.UsuarioAplicacion, m.Archivos, m.Bytes, zip));
                }
                catch (Exception)
                {
                    // Un manifiesto dañado no debe impedir ver el resto.
                }
            }

            return lista.OrderByDescending(r => r.FechaHora).ToList();
        }

        public Result ExtraerA(Respaldo respaldo, string carpeta)
        {
            Guard.ContraNulo(respaldo, nameof(respaldo));
            Guard.ContraNuloOVacio(carpeta, nameof(carpeta));

            try
            {
                if (!File.Exists(respaldo.RutaArchivo))
                    return Result.Fail($"El archivo del respaldo no existe: {respaldo.RutaArchivo}");

                Directory.CreateDirectory(carpeta);
                ZipFile.ExtractToDirectory(respaldo.RutaArchivo, carpeta, overwriteFiles: true);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail($"No se pudo leer el respaldo {respaldo.Id}: {ex.Message}", ex);
            }
        }

        public void Depurar(string ambiente, string sistemaCodigo, int conservar)
        {
            if (conservar < 1) conservar = 1; // nunca se borra el último

            foreach (var viejo in Listar(ambiente, sistemaCodigo).Skip(conservar))
            {
                TryEliminar(Path.ChangeExtension(viejo.RutaArchivo, ".json")); // primero el manifiesto: deja de listarse
                TryEliminar(viejo.RutaArchivo);
            }
        }

        private string CarpetaDe(string ambiente, string sistemaCodigo) =>
            Path.Combine(_raiz, Seguro(ambiente), Seguro(sistemaCodigo));

        private static string Seguro(string nombre)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                nombre = nombre.Replace(c, '_');
            return nombre.Trim();
        }

        private static void TryEliminar(string ruta)
        {
            try { File.Delete(ruta); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
