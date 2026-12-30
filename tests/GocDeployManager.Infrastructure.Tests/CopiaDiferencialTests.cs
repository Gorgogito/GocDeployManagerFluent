using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Infrastructure.Deploy;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class CopiaDiferencialTests
    {
        private CarpetaTemporalDePrueba _temp;
        private string _origen;
        private string _destino;
        private Dictionary<string, ResultadoArchivo> _resultados;

        [SetUp]
        public void SetUp()
        {
            _temp = new CarpetaTemporalDePrueba();
            _origen = Path.Combine(_temp.Ruta, "origen");
            _destino = Path.Combine(_temp.Ruta, "destino");
            Directory.CreateDirectory(_origen);
            Directory.CreateDirectory(_destino);
        }

        [TearDown]
        public void TearDown() => _temp.Dispose();

        private void Escribir(string carpeta, string nombre, string contenido, DateTime? fecha = null)
        {
            var ruta = Path.Combine(carpeta, nombre);
            Directory.CreateDirectory(Path.GetDirectoryName(ruta));
            File.WriteAllText(ruta, contenido);
            if (fecha.HasValue) File.SetLastWriteTimeUtc(ruta, fecha.Value);
        }

        private void Copiar(bool soloCambios = true, params string[] exclusiones)
        {
            _resultados = new Dictionary<string, ResultadoArchivo>(StringComparer.OrdinalIgnoreCase);
            var r = new FileDeployer(soloCambios).Copiar(_origen, _destino, exclusiones, (n, res) => _resultados[n] = res);
            Assert.That(r.IsSuccess, Is.True, r.Error);
        }

        [Test]
        public void PrimeraCopia_CopiaTodo()
        {
            Escribir(_origen, "a.dll", "uno");
            Escribir(_origen, @"sub\b.dll", "dos");

            Copiar();

            Assert.That(_resultados.Values, Is.All.EqualTo(ResultadoArchivo.Copiado));
            Assert.That(File.ReadAllText(Path.Combine(_destino, "a.dll")), Is.EqualTo("uno"));
            Assert.That(File.ReadAllText(Path.Combine(_destino, @"sub\b.dll")), Is.EqualTo("dos"));
        }

        [Test]
        public void SegundaCopiaIdentica_NoReescribeNada()
        {
            Escribir(_origen, "a.dll", "uno");
            Copiar();
            // Si se reescribiera, el archivo cambiaría de fecha: se la fija a una distinta para detectarlo.
            var marca = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(Path.Combine(_destino, "a.dll"), marca);
            File.SetLastWriteTimeUtc(Path.Combine(_origen, "a.dll"), marca);

            Copiar();

            Assert.That(_resultados["a.dll"], Is.EqualTo(ResultadoArchivo.SinCambios));
            Assert.That(File.GetLastWriteTimeUtc(Path.Combine(_destino, "a.dll")), Is.EqualTo(marca));
        }

        [Test]
        public void MismoTamanoYContenido_ConDistintaFecha_SeConsideraSinCambios_ComoDespuesDeUnClonNuevo()
        {
            Escribir(_origen, "a.dll", "igual", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Escribir(_destino, "a.dll", "igual", new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            Copiar();

            Assert.That(_resultados["a.dll"], Is.EqualTo(ResultadoArchivo.SinCambios));
        }

        [Test]
        public void MismoTamanoYDistintoContenido_SeCopia_AunqueLaFechaSeaIgual_NoSeSaltaUnCambioReal()
        {
            // Misma longitud Y MISMA fecha: la fecha no es un atajo, se comparan los bytes y se detecta la diferencia.
            var fecha = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Escribir(_origen, "a.dll", "AAAA", fecha);
            Escribir(_destino, "a.dll", "BBBB", fecha);

            Copiar();

            Assert.That(_resultados["a.dll"], Is.EqualTo(ResultadoArchivo.Copiado));
            Assert.That(File.ReadAllText(Path.Combine(_destino, "a.dll")), Is.EqualTo("AAAA"));
        }

        [Test]
        public void DistintoTamano_SeCopia()
        {
            Escribir(_origen, "a.dll", "nuevo y mas largo");
            Escribir(_destino, "a.dll", "viejo");

            Copiar();

            Assert.That(_resultados["a.dll"], Is.EqualTo(ResultadoArchivo.Copiado));
        }

        [Test]
        public void SoloSeCopianLosArchivosQueCambiaron()
        {
            Escribir(_origen, "igual.dll", "x");
            Escribir(_origen, "cambia.dll", "v1");
            Copiar();

            Escribir(_origen, "cambia.dll", "version 2");
            Escribir(_origen, "nuevo.dll", "n");
            Copiar();

            Assert.That(_resultados["igual.dll"], Is.EqualTo(ResultadoArchivo.SinCambios));
            Assert.That(_resultados["cambia.dll"], Is.EqualTo(ResultadoArchivo.Copiado));
            Assert.That(_resultados["nuevo.dll"], Is.EqualTo(ResultadoArchivo.Copiado));
        }

        [Test]
        public void ElResultadoEnDiscoEsElMismoQueConLaCopiaCompleta_IncluidoElBorradoDeLoQueSobra()
        {
            Escribir(_origen, "a.dll", "a");
            Escribir(_origen, @"sub\b.dll", "b");
            Copiar();
            Escribir(_destino, "huerfano.dll", "sobra");
            Escribir(_destino, @"carpetaVieja\x.dll", "sobra");
            Escribir(_origen, "a.dll", "a cambiado");

            Copiar();

            var archivos = Directory.GetFiles(_destino, "*", SearchOption.AllDirectories)
                .Select(p => p.Substring(_destino.Length + 1)).OrderBy(p => p).ToList();
            Assert.That(archivos, Is.EqualTo(new[] { "a.dll", @"sub\b.dll" }));
            Assert.That(File.ReadAllText(Path.Combine(_destino, "a.dll")), Is.EqualTo("a cambiado"));
        }

        [Test]
        public void ArchivoProtegido_SigueInformandoseComoProtegido_NoComoSinCambios()
        {
            Escribir(_origen, "web.config", "nueva");
            Escribir(_destino, "web.config", "nueva");

            Copiar(true, "web.config");

            Assert.That(_resultados["web.config"], Is.EqualTo(ResultadoArchivo.Protegido));
        }

        [Test]
        public void ConLaCopiaDiferencialDesactivada_SeReescribeTodo()
        {
            Escribir(_origen, "a.dll", "igual");
            Copiar();

            Copiar(soloCambios: false);

            Assert.That(_resultados["a.dll"], Is.EqualTo(ResultadoArchivo.Copiado));
        }

        [Test]
        public void ArchivoGrandeConUnSoloByteDistinto_SeDetecta()
        {
            var bytes = new byte[300_000];
            new Random(1).NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(_destino, "grande.bin"), bytes);
            File.SetLastWriteTimeUtc(Path.Combine(_destino, "grande.bin"), new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            bytes[299_999] ^= 0xFF;
            File.WriteAllBytes(Path.Combine(_origen, "grande.bin"), bytes);

            Copiar();

            Assert.That(_resultados["grande.bin"], Is.EqualTo(ResultadoArchivo.Copiado));
            Assert.That(File.ReadAllBytes(Path.Combine(_destino, "grande.bin")), Is.EqualTo(bytes));
        }
    }
}
