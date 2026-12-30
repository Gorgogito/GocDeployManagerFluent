using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace GocDeployManager.Infrastructure.Actualizacion
{
    /// <summary>Lo que publica el equipo de TI junto al ZIP (actualizacion.json). Lo genera installer\publish.ps1.</summary>
    public sealed class ManifiestoDeActualizacion
    {
        public string Version { get; set; }
        public string Archivo { get; set; }
        public string Sha256 { get; set; }
        public string Notas { get; set; }
        public string Publicada { get; set; }
    }

    public sealed class ActualizacionException : Exception
    {
        public ActualizacionException(string mensaje, Exception interna = null) : base(mensaje, interna) { }
    }

    /// <summary>
    /// Busca, descarga y verifica una versión nueva. El origen es una carpeta (típicamente un recurso compartido de red) o una
    /// URL http(s) que contiene <c>actualizacion.json</c> y el ZIP que éste indica. No instala nada: devuelve la carpeta con el
    /// paquete ya extraído y comprobado, y quien llama decide cómo y cuándo aplicarlo.
    /// </summary>
    public sealed class ActualizadorDeAplicacion
    {
        public const string NombreManifiesto = "actualizacion.json";

        private readonly string _origen;
        private readonly Func<HttpClient> _http;

        public Version VersionActual { get; }
        public bool EsUrl { get; }

        public ActualizadorDeAplicacion(string origen, Version versionActual, Func<HttpClient> fabricaHttp = null)
        {
            if (string.IsNullOrWhiteSpace(origen)) throw new ArgumentException("El origen de actualizaciones es obligatorio.", nameof(origen));
            _origen = origen.Trim();
            VersionActual = versionActual ?? throw new ArgumentNullException(nameof(versionActual));
            EsUrl = _origen.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || _origen.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            _http = fabricaHttp ?? (() => new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
        }

        public string Origen => _origen;

        /// <summary>El manifiesto de la versión publicada si es más nueva que la instalada; null si ya se está al día.</summary>
        public async Task<ManifiestoDeActualizacion> BuscarAsync(CancellationToken ct = default)
        {
            string texto;
            try
            {
                if (EsUrl)
                {
                    using (var http = _http())
                        texto = await http.GetStringAsync(Combinar(NombreManifiesto)).ConfigureAwait(false);
                }
                else
                {
                    var ruta = Path.Combine(_origen, NombreManifiesto);
                    if (!File.Exists(ruta)) throw new ActualizacionException($"No se encontró {NombreManifiesto} en {_origen}.");
                    texto = await Task.Run(() => File.ReadAllText(ruta), ct).ConfigureAwait(false);
                }
            }
            catch (ActualizacionException) { throw; }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new ActualizacionException($"No se pudo consultar el origen de actualizaciones ({_origen}): {ex.Message}", ex);
            }

            ManifiestoDeActualizacion manifiesto;
            try { manifiesto = JsonConvert.DeserializeObject<ManifiestoDeActualizacion>(texto); }
            catch (JsonException ex) { throw new ActualizacionException($"{NombreManifiesto} no es un JSON válido: {ex.Message}", ex); }

            Validar(manifiesto);
            return Version.Parse(manifiesto.Version) > VersionActual ? manifiesto : null;
        }

        private static void Validar(ManifiestoDeActualizacion m)
        {
            if (m == null || string.IsNullOrWhiteSpace(m.Version) || !Version.TryParse(m.Version, out _))
                throw new ActualizacionException($"{NombreManifiesto} no indica una versión válida.");
            if (string.IsNullOrWhiteSpace(m.Archivo) || m.Archivo != Path.GetFileName(m.Archivo) || !m.Archivo.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new ActualizacionException($"{NombreManifiesto} indica un archivo no válido (debe ser el nombre de un .zip, sin rutas).");
            if (string.IsNullOrWhiteSpace(m.Sha256) || m.Sha256.Trim().Length != 64)
                throw new ActualizacionException($"{NombreManifiesto} no trae la huella SHA-256 del paquete: no se puede comprobar su integridad.");
        }

        /// <summary>
        /// Trae el ZIP, comprueba su huella, lo extrae en una carpeta nueva dentro de <paramref name="carpetaTrabajo"/> y verifica que
        /// sea un paquete de la versión anunciada (con su instalador y su ejecutable). Devuelve la carpeta extraída.
        /// </summary>
        public async Task<string> PrepararAsync(ManifiestoDeActualizacion manifiesto, string carpetaTrabajo, IProgress<int> progreso = null, CancellationToken ct = default)
        {
            Validar(manifiesto);
            Directory.CreateDirectory(carpetaTrabajo);
            var zip = Path.Combine(carpetaTrabajo, manifiesto.Archivo);
            var extraida = Path.Combine(carpetaTrabajo, "paquete-" + manifiesto.Version);

            try
            {
                if (Directory.Exists(extraida)) Directory.Delete(extraida, true);
                await Traer(manifiesto.Archivo, zip, progreso, ct).ConfigureAwait(false);

                var huella = await Task.Run(() => HuellaDe(zip), ct).ConfigureAwait(false);
                if (!string.Equals(huella, manifiesto.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new ActualizacionException("El paquete descargado no coincide con su huella SHA-256: está dañado o fue modificado. No se instaló nada.");

                await Task.Run(() => ZipFile.ExtractToDirectory(zip, extraida), ct).ConfigureAwait(false);
                ComprobarPaquete(extraida, manifiesto.Version);
                return extraida;
            }
            catch (ActualizacionException) { Limpiar(extraida); throw; }
            catch (OperationCanceledException) { Limpiar(extraida); throw; }
            catch (Exception ex)
            {
                Limpiar(extraida);
                throw new ActualizacionException($"No se pudo preparar la actualización: {ex.Message}", ex);
            }
            finally { try { File.Delete(zip); } catch { } }
        }

        private static void ComprobarPaquete(string carpeta, string version)
        {
            foreach (var requerido in new[] { "install.ps1", Path.Combine("app", "GocDeployManager.exe"), "version.txt" })
                if (!File.Exists(Path.Combine(carpeta, requerido)))
                    throw new ActualizacionException($"El paquete no es válido: falta {requerido}.");

            var versionPaquete = File.ReadAllText(Path.Combine(carpeta, "version.txt")).Trim();
            if (versionPaquete != version)
                throw new ActualizacionException($"El paquete es de la versión {versionPaquete}, pero se anunció la {version}.");
        }

        private async Task Traer(string archivo, string destino, IProgress<int> progreso, CancellationToken ct)
        {
            const int Bloque = 81920;
            if (EsUrl)
            {
                using (var http = _http())
                using (var respuesta = await http.GetAsync(Combinar(archivo), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    respuesta.EnsureSuccessStatusCode();
                    var total = respuesta.Content.Headers.ContentLength ?? -1;
                    using (var origen = await respuesta.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var salida = File.Create(destino))
                        await Copiar(origen, salida, total, progreso, ct, Bloque).ConfigureAwait(false);
                }
                return;
            }

            var ruta = Path.Combine(_origen, archivo);
            if (!File.Exists(ruta)) throw new ActualizacionException($"No se encontró el paquete {archivo} en {_origen}.");
            using (var origen = File.OpenRead(ruta))
            using (var salida = File.Create(destino))
                await Copiar(origen, salida, origen.Length, progreso, ct, Bloque).ConfigureAwait(false);
        }

        private static async Task Copiar(Stream origen, Stream destino, long total, IProgress<int> progreso, CancellationToken ct, int bloque)
        {
            var buffer = new byte[bloque];
            long leidos = 0;
            int n;
            var ultimo = -1;
            while ((n = await origen.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
            {
                await destino.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                leidos += n;
                if (total > 0 && progreso != null)
                {
                    var pct = (int)(leidos * 100 / total);
                    if (pct != ultimo) { ultimo = pct; progreso.Report(pct); }
                }
            }
        }

        private string Combinar(string nombre) => _origen.TrimEnd('/') + "/" + Uri.EscapeDataString(nombre);

        public static string HuellaDe(string archivo)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(archivo))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        private static void Limpiar(string carpeta)
        {
            try { if (Directory.Exists(carpeta)) Directory.Delete(carpeta, true); } catch { }
        }
    }
}
