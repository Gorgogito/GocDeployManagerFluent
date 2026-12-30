using System.Collections.Generic;
using System.IO;
using System.Linq;
using GocDeployManager.Infrastructure.Deploy;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class ZipRespaldoStoreTests
    {
        private static string Escribir(string carpeta, string relativa, string texto)
        {
            var ruta = Path.Combine(carpeta, relativa);
            Directory.CreateDirectory(Path.GetDirectoryName(ruta));
            File.WriteAllText(ruta, texto);
            return ruta;
        }

        [Test]
        public void Crear_SiElDestinoNoExisteOEstaVacio_NoHayNadaQueRespaldar()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var store = new ZipRespaldoStore(Path.Combine(temp.Ruta, "resp"));
                var vacio = Path.Combine(temp.Ruta, "vacio");
                Directory.CreateDirectory(vacio);

                Assert.That(store.Crear("Prod", "SIT", Path.Combine(temp.Ruta, "no-existe"), "GOC-1", "ana").Value, Is.Null);
                Assert.That(store.Crear("Prod", "SIT", vacio, "GOC-1", "ana").Value, Is.Null);
                Assert.That(store.Listar(), Is.Empty);
            }
        }

        [Test]
        public void CrearYExtraer_ConservaElContenidoIncluidasLasSubcarpetas()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var destino = Path.Combine(temp.Ruta, "destino");
                Escribir(destino, "index.html", "hola");
                Escribir(destino, @"bin\app.dll", "binario");
                var store = new ZipRespaldoStore(Path.Combine(temp.Ruta, "resp"));

                var creado = store.Crear("Prod", "SIT", destino, "GOC-1", "ana");

                Assert.That(creado.IsSuccess, Is.True);
                Assert.That(creado.Value.Archivos, Is.EqualTo(2));
                Assert.That(creado.Value.Referencia, Is.EqualTo("GOC-1"));

                var salida = Path.Combine(temp.Ruta, "salida");
                Assert.That(store.ExtraerA(creado.Value, salida).IsSuccess, Is.True);
                Assert.That(File.ReadAllText(Path.Combine(salida, "index.html")), Is.EqualTo("hola"));
                Assert.That(File.ReadAllText(Path.Combine(salida, "bin", "app.dll")), Is.EqualTo("binario"));
            }
        }

        [Test]
        public void Listar_FiltraPorAmbienteYSistema_YOrdenaDelMasRecienteAlMasAntiguo()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var destino = Path.Combine(temp.Ruta, "destino");
                Escribir(destino, "a.txt", "1");
                var store = new ZipRespaldoStore(Path.Combine(temp.Ruta, "resp"));

                var primero = store.Crear("Prod", "SIT", destino, "GOC-1", "ana").Value;
                var segundo = store.Crear("Prod", "SIT", destino, "GOC-2", "ana").Value;
                store.Crear("Prod", "IDI", destino, "GOC-3", "ana");
                store.Crear("Test", "SIT", destino, "GOC-4", "ana");

                Assert.That(store.Listar(), Has.Count.EqualTo(4));
                var sit = store.Listar("Prod", "SIT");
                Assert.That(sit.Select(r => r.Id), Is.EqualTo(new[] { segundo.Id, primero.Id }));
                Assert.That(store.Listar("Prod"), Has.Count.EqualTo(3));
            }
        }

        [Test]
        public void Depurar_ConservaLosMasRecientes_SoloDelAmbienteYSistemaIndicados()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var destino = Path.Combine(temp.Ruta, "destino");
                Escribir(destino, "a.txt", "1");
                var store = new ZipRespaldoStore(Path.Combine(temp.Ruta, "resp"));

                for (var i = 0; i < 4; i++) store.Crear("Prod", "SIT", destino, "GOC-" + i, "ana");
                store.Crear("Prod", "IDI", destino, "GOC-9", "ana");

                store.Depurar("Prod", "SIT", 2);

                var restantes = store.Listar("Prod", "SIT");
                Assert.That(restantes.Select(r => r.Referencia), Is.EqualTo(new[] { "GOC-3", "GOC-2" }));
                Assert.That(store.Listar("Prod", "IDI"), Has.Count.EqualTo(1));
                Assert.That(Directory.GetFiles(Path.Combine(temp.Ruta, "resp", "Prod", "SIT")), Has.Length.EqualTo(4)); // 2 zip + 2 json
            }
        }

        [Test]
        public void Listar_IgnoraManifiestosDañadosYRespaldosSinZip()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var raiz = Path.Combine(temp.Ruta, "resp");
                var destino = Path.Combine(temp.Ruta, "destino");
                Escribir(destino, "a.txt", "1");
                var store = new ZipRespaldoStore(raiz);
                store.Crear("Prod", "SIT", destino, "GOC-1", "ana");

                var carpeta = Path.Combine(raiz, "Prod", "SIT");
                File.WriteAllText(Path.Combine(carpeta, "roto.json"), "{ no es json");
                File.WriteAllText(Path.Combine(carpeta, "roto.zip"), "x");
                File.WriteAllText(Path.Combine(carpeta, "huerfano.json"), "{}");

                Assert.That(store.Listar("Prod", "SIT"), Has.Count.EqualTo(1));
            }
        }

        [Test]
        public void Restaurar_ConFileDeployer_DejaElDestinoComoEstabaYRespetaLosArchivosProtegidos()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var destino = Path.Combine(temp.Ruta, "destino");
                Escribir(destino, "index.html", "v1");
                Escribir(destino, "web.config", "config-original");
                var store = new ZipRespaldoStore(Path.Combine(temp.Ruta, "resp"));
                var respaldo = store.Crear("Prod", "SIT", destino, "GOC-1", "ana").Value;

                // "Despliegue" posterior: cambia un archivo, agrega otro y la config del ambiente se ajusta a mano.
                Escribir(destino, "index.html", "v2");
                Escribir(destino, "nuevo.html", "solo en v2");
                Escribir(destino, "web.config", "config-ajustada-a-mano");

                var extraido = Path.Combine(temp.Ruta, "extraido");
                store.ExtraerA(respaldo, extraido);
                var copia = new FileDeployer().Copiar(extraido, destino, new List<string> { "web.config" });

                Assert.That(copia.IsSuccess, Is.True);
                Assert.That(File.ReadAllText(Path.Combine(destino, "index.html")), Is.EqualTo("v1"));
                Assert.That(File.Exists(Path.Combine(destino, "nuevo.html")), Is.False);
                Assert.That(File.ReadAllText(Path.Combine(destino, "web.config")), Is.EqualTo("config-ajustada-a-mano"));
            }
        }
    }
}
