using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GocDeployManager.Infrastructure.Actualizacion;
using Newtonsoft.Json;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class ActualizadorTests
    {
        private string _origen;
        private string _trabajo;

        [SetUp]
        public void SetUp()
        {
            _origen = Path.Combine(Path.GetTempPath(), "gocupd-o-" + Guid.NewGuid().ToString("N"));
            _trabajo = Path.Combine(Path.GetTempPath(), "gocupd-t-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_origen);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var d in new[] { _origen, _trabajo }) try { Directory.Delete(d, true); } catch { }
        }

        /// <summary>Crea un paquete como el de publish.ps1 y su manifiesto en la carpeta de origen.</summary>
        private ManifiestoDeActualizacion Publicar(string version, bool incompleto = false, string versionInterna = null, string sha = null)
        {
            var armado = Path.Combine(_origen, "armado-" + version);
            Directory.CreateDirectory(Path.Combine(armado, "app"));
            File.WriteAllText(Path.Combine(armado, "install.ps1"), "# instalador");
            if (!incompleto) File.WriteAllText(Path.Combine(armado, "app", "GocDeployManager.exe"), "exe");
            File.WriteAllText(Path.Combine(armado, "version.txt"), versionInterna ?? version);
            var zip = Path.Combine(_origen, $"GocDeployManager-{version}.zip");
            ZipFile.CreateFromDirectory(armado, zip);
            Directory.Delete(armado, true);

            var m = new ManifiestoDeActualizacion
            {
                Version = version, Archivo = Path.GetFileName(zip), Notas = "Novedades de prueba",
                Sha256 = sha ?? ActualizadorDeAplicacion.HuellaDe(zip),
            };
            File.WriteAllText(Path.Combine(_origen, ActualizadorDeAplicacion.NombreManifiesto), JsonConvert.SerializeObject(m));
            return m;
        }

        private ActualizadorDeAplicacion Carpeta(string actual = "2.3.7") => new ActualizadorDeAplicacion(_origen, Version.Parse(actual));

        [Test]
        public async Task Buscar_ConVersionMasNueva_DevuelveElManifiesto()
        {
            Publicar("2.4.0");
            var m = await Carpeta().BuscarAsync();
            Assert.That(m, Is.Not.Null);
            Assert.That(m.Version, Is.EqualTo("2.4.0"));
            Assert.That(m.Notas, Is.EqualTo("Novedades de prueba"));
        }

        [TestCase("2.3.7")]
        [TestCase("2.3.6")]
        [TestCase("1.0.0")]
        public async Task Buscar_ConLaMismaOUnaMasVieja_NoOfreceNada(string publicada)
        {
            Publicar(publicada);
            Assert.That(await Carpeta("2.3.7").BuscarAsync(), Is.Null);
        }

        [Test]
        public async Task Buscar_CompararVersionesComoNumeros_NoComoTexto()
        {
            Publicar("2.10.0");
            Assert.That(await Carpeta("2.9.0").BuscarAsync(), Is.Not.Null, "2.10.0 es mayor que 2.9.0");
        }

        [Test]
        public void Buscar_SinManifiesto_ExplicaQueFalta()
        {
            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().BuscarAsync());
            Assert.That(ex.Message, Does.Contain("actualizacion.json"));
        }

        [Test]
        public void Buscar_ConManifiestoInvalido_Falla()
        {
            File.WriteAllText(Path.Combine(_origen, "actualizacion.json"), "{ esto no es json");
            Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().BuscarAsync());

            File.WriteAllText(Path.Combine(_origen, "actualizacion.json"), "{\"Version\":\"abc\",\"Archivo\":\"x.zip\",\"Sha256\":\"" + new string('a', 64) + "\"}");
            Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().BuscarAsync());
        }

        [TestCase("..\\otro.zip")]
        [TestCase("sub/otro.zip")]
        [TestCase("programa.exe")]
        [TestCase("")]
        public void Buscar_RechazaArchivosConRutaOQueNoSonZip(string archivo)
        {
            File.WriteAllText(Path.Combine(_origen, "actualizacion.json"),
                JsonConvert.SerializeObject(new ManifiestoDeActualizacion { Version = "9.0.0", Archivo = archivo, Sha256 = new string('a', 64) }));
            Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().BuscarAsync());
        }

        [Test]
        public void Buscar_SinHuella_NoSeConfia()
        {
            File.WriteAllText(Path.Combine(_origen, "actualizacion.json"),
                JsonConvert.SerializeObject(new ManifiestoDeActualizacion { Version = "9.0.0", Archivo = "x.zip" }));
            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().BuscarAsync());
            Assert.That(ex.Message, Does.Contain("SHA-256"));
        }

        [Test]
        public async Task Preparar_ExtraeElPaqueteVerificado_YReportaProgreso()
        {
            var m = Publicar("2.4.0");
            var avances = new System.Collections.Generic.List<int>();

            var carpeta = await Carpeta().PrepararAsync(m, _trabajo, new Progress<int>(avances.Add));

            Assert.That(File.Exists(Path.Combine(carpeta, "install.ps1")), Is.True);
            Assert.That(File.Exists(Path.Combine(carpeta, "app", "GocDeployManager.exe")), Is.True);
            Assert.That(File.Exists(Path.Combine(_trabajo, m.Archivo)), Is.False, "el ZIP descargado se borra");
        }

        [Test]
        public void Preparar_ConHuellaIncorrecta_NoExtraeNada()
        {
            var m = Publicar("2.4.0", sha: new string('0', 64));

            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().PrepararAsync(m, _trabajo));

            Assert.That(ex.Message, Does.Contain("SHA-256"));
            Assert.That(Directory.Exists(Path.Combine(_trabajo, "paquete-2.4.0")), Is.False);
        }

        [Test]
        public void Preparar_ConPaqueteIncompleto_Falla()
        {
            var m = Publicar("2.4.0", incompleto: true);
            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().PrepararAsync(m, _trabajo));
            Assert.That(ex.Message, Does.Contain("GocDeployManager.exe"));
            Assert.That(Directory.Exists(Path.Combine(_trabajo, "paquete-2.4.0")), Is.False, "no deja un paquete a medias");
        }

        [Test]
        public void Preparar_SiElPaqueteEsDeOtraVersionQueLaAnunciada_Falla()
        {
            var m = Publicar("2.4.0", versionInterna: "2.1.0");
            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().PrepararAsync(m, _trabajo));
            Assert.That(ex.Message, Does.Contain("2.1.0"));
        }

        [Test]
        public void Preparar_SiElZipNoEsta_ExplicaCual()
        {
            var m = Publicar("2.4.0");
            File.Delete(Path.Combine(_origen, m.Archivo));
            var ex = Assert.ThrowsAsync<ActualizacionException>(() => Carpeta().PrepararAsync(m, _trabajo));
            Assert.That(ex.Message, Does.Contain(m.Archivo));
        }

        // ── Origen por HTTP ──

        private sealed class ServidorFalso : HttpMessageHandler
        {
            public string CarpetaServida;
            public HttpStatusCode? Forzar;
            public System.Collections.Generic.List<string> Pedidos = new System.Collections.Generic.List<string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Pedidos.Add(request.RequestUri.ToString());
                if (Forzar.HasValue) return Task.FromResult(new HttpResponseMessage(Forzar.Value));
                var archivo = Path.Combine(CarpetaServida, Uri.UnescapeDataString(request.RequestUri.Segments.Last()));
                if (!File.Exists(archivo)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(archivo)) });
            }
        }

        [Test]
        public async Task PorHttp_BuscaYDescargaDeLaUrl()
        {
            var m = Publicar("2.4.0");
            var servidor = new ServidorFalso { CarpetaServida = _origen };
            var act = new ActualizadorDeAplicacion("https://ti.ejemplo.local/goc/", Version.Parse("2.3.7"), () => new HttpClient(servidor, false));

            var encontrado = await act.BuscarAsync();
            var carpeta = await act.PrepararAsync(encontrado, _trabajo);

            Assert.That(act.EsUrl, Is.True);
            Assert.That(servidor.Pedidos, Is.EqualTo(new[] { "https://ti.ejemplo.local/goc/actualizacion.json", "https://ti.ejemplo.local/goc/" + m.Archivo }));
            Assert.That(File.Exists(Path.Combine(carpeta, "install.ps1")), Is.True);
        }

        [Test]
        public void PorHttp_SiElServidorFalla_DaUnMensajeComprensible()
        {
            var servidor = new ServidorFalso { Forzar = HttpStatusCode.InternalServerError };
            var act = new ActualizadorDeAplicacion("https://ti.ejemplo.local/goc", Version.Parse("2.3.7"), () => new HttpClient(servidor, false));

            var ex = Assert.ThrowsAsync<ActualizacionException>(() => act.BuscarAsync());

            Assert.That(ex.Message, Does.Contain("https://ti.ejemplo.local/goc"));
        }
    }
}
