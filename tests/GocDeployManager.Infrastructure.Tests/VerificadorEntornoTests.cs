using System;
using System.IO;
using GocDeployManager.Infrastructure.Deploy;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class VerificadorEntornoTests
    {
        private static VerificadorEntorno Crear(string git = "cmd.exe", string msbuild = @"C:\Windows\System32\cmd.exe") =>
            new VerificadorEntorno(git, msbuild);

        [Test]
        public void VerificarGit_SiElEjecutableNoExiste_FallaConMensajeAccionable()
        {
            var r = Crear(git: @"C:\no-existe\git-falso.exe").VerificarGit();

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("RutaGitExe"));
        }

        [Test]
        public void VerificarGit_ConUnEjecutableQueResponde_EsCorrecto()
        {
            // cmd.exe /? no es "--version"; se usa un .cmd que devuelve 0 para cualquier argumento.
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var falso = Path.Combine(temp.Ruta, "git.cmd");
                File.WriteAllText(falso, "@echo git version 2.0\r\n");
                Assert.That(Crear(git: falso).VerificarGit().IsSuccess, Is.True);

                var roto = Path.Combine(temp.Ruta, "roto.cmd");
                File.WriteAllText(roto, "@exit /b 3\r\n");
                Assert.That(Crear(git: roto).VerificarGit().Error, Does.Contain("código 3"));
            }
        }

        [Test]
        public void VerificarMsBuild_ExisteONo()
        {
            Assert.That(Crear().VerificarMsBuild().IsSuccess, Is.True);
            Assert.That(Crear(msbuild: @"C:\no-existe\MSBuild.exe").VerificarMsBuild().Error, Does.Contain("RutaMsBuildExe"));
        }

        [Test]
        public void VerificarCarpetaEscribible_CarpetaExistente_Correcto_YNoDejaArchivos()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                Assert.That(Crear().VerificarCarpetaEscribible(temp.Ruta).IsSuccess, Is.True);
                Assert.That(Directory.GetFileSystemEntries(temp.Ruta), Is.Empty);
            }
        }

        [Test]
        public void VerificarCarpetaEscribible_CarpetaQueAunNoExiste_SeVerificaLaCarpetaDondeSeCrearia()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var futura = Path.Combine(temp.Ruta, "nueva", "sub");
                Assert.That(Crear().VerificarCarpetaEscribible(futura).IsSuccess, Is.True);
                Assert.That(Directory.Exists(futura), Is.False); // no se crea nada
            }
        }

        [Test]
        public void VerificarCarpetaEscribible_SiElDestinoOUnTramoEsUnArchivo_Falla()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var archivo = Path.Combine(temp.Ruta, "SIT");
                File.WriteAllText(archivo, "no soy una carpeta");

                var v = Crear();
                Assert.That(v.VerificarCarpetaEscribible(archivo).Error, Does.Contain("es un archivo, no una carpeta"));
                Assert.That(v.VerificarCarpetaEscribible(Path.Combine(archivo, "sub", "carpeta")).Error, Does.Contain("es un archivo, no una carpeta"));
            }
        }

        [Test]
        public void VerificarCarpetaEscribible_SiNoHayNingunaCarpetaExistente_Falla()
        {
            var r = Crear().VerificarCarpetaEscribible(@"\\servidor-que-no-existe-" + Guid.NewGuid().ToString("N") + @"\recurso\carpeta");

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("no es accesible"));
        }

        [Test]
        public void VerificarCarpetaEscribible_CarpetaDeSoloLectura_Falla()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                // C:\Windows\System32 no admite escritura al usuario normal (si se ejecutara como administrador, se omite).
                var r = Crear().VerificarCarpetaEscribible(@"C:\Windows\System32\config");
                if (r.IsSuccess) Assert.Ignore("Se ejecuta con privilegios elevados: no se puede simular una carpeta de solo lectura.");
                Assert.That(r.Error, Does.Contain("No se puede escribir"));
            }
        }

        [Test]
        public void ObtenerEspacioLibre_RutaExistenteOInexistenteBajoUnaExistente_DevuelveBytes()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var v = Crear();
                Assert.That(v.ObtenerEspacioLibre(temp.Ruta), Is.GreaterThan(0));
                Assert.That(v.ObtenerEspacioLibre(Path.Combine(temp.Ruta, "no", "existe")), Is.GreaterThan(0));
            }
        }

        [Test]
        public void ObtenerEspacioLibre_RutaInaccesible_DevuelveNull() =>
            Assert.That(Crear().ObtenerEspacioLibre(@"\\servidor-que-no-existe-" + Guid.NewGuid().ToString("N") + @"\x"), Is.Null);
    }
}
