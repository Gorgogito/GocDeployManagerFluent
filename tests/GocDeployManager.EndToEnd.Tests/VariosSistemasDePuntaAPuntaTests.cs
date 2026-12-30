using System;
using System.IO;
using System.Linq;
using GocDeployManager.Domain.Entities;
using NUnit.Framework;

namespace GocDeployManager.EndToEnd.Tests
{
    /// <summary>Dos sistemas en el mismo despliegue, con git, MSBuild y copia de archivos reales: todo o nada.</summary>
    [TestFixture]
    public class VariosSistemasDePuntaAPuntaTests
    {
        private EntornoDeDespliegue _e;

        [OneTimeSetUp]
        public void VerificarHerramientas()
        {
            if (!RepositorioGitDePrueba.GitDisponible())
                Assert.Ignore("git no está disponible en esta máquina.");
            if (!EntornoDeDespliegue.MsBuildDisponible())
                Assert.Ignore($"No existe {EntornoDeDespliegue.RutaMsBuildExe} (MSBuild de .NET Framework).");
        }

        [SetUp]
        public void SetUp()
        {
            _e = new EntornoDeDespliegue(conSegundoSistema: true);
            foreach (var repo in new[] { _e.Repositorio, _e.RepositorioIdi })
            {
                repo.EscribirProyecto(queCompile: true);
                repo.EscribirWeb("index.html", "version 1");
                repo.EscribirWeb(@"bin\app.dll", "binario v1");
                repo.Commit("v1");
            }

            var primero = _e.Orquestador.EjecutarDespliegue(_e.SolicitudAmbosSistemas());
            Assert.That(primero.IsSuccess, Is.True, primero.Error + Environment.NewLine + string.Join(Environment.NewLine, _e.Logger.Lineas));
        }

        [TearDown]
        public void TearDown() => _e.Dispose();

        [Test]
        public void SiLaCopiaDelSegundoFallaAMedias_SeRevierteElSegundoYTambienElPrimero()
        {
            // En el ambiente de IDI hay una CARPETA llamada nuevo.html: la versión 2 trae un archivo con ese nombre, así que
            // su copia falla después de haber copiado index.html (el sistema queda a medias).
            Directory.CreateDirectory(Path.Combine(_e.DestinoIdi, "nuevo.html"));
            foreach (var repo in new[] { _e.Repositorio, _e.RepositorioIdi })
            {
                repo.EscribirWeb("index.html", "version 2");
                repo.EscribirWeb("nuevo.html", "archivo nuevo de la version 2");
                repo.Commit("v2");
            }

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.SolicitudAmbosSistemas());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("[IDI] Copia").And.Contain("Se revirtió automáticamente: IDI, SIT"));

            // SIT llegó a copiarse completo y se devolvió a la versión 1.
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 1"));
            Assert.That(_e.ExisteEnDestino("nuevo.html"), Is.False);
            // IDI quedó a medias (index.html ya era la versión 2) y se devolvió a la versión 1.
            Assert.That(_e.LeerDestinoIdi("index.html"), Is.EqualTo("version 1"));
            Assert.That(Directory.Exists(Path.Combine(_e.DestinoIdi, "nuevo.html")), Is.True, "la carpeta ya existía antes del despliegue: el estado anterior se restaura exacto");
            Assert.That(File.Exists(Path.Combine(_e.DestinoIdi, "nuevo.html")), Is.False);

            var ultimo = _e.HistorialCompleto().Last();
            Assert.That(ultimo.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(ultimo.Sistemas, Is.EqualTo(new[] { "SIT", "IDI" }));
            Assert.That(_e.DespliegueEnCursoRegistros(), Is.EqualTo(0));
        }

        [Test]
        public void SiElSegundoNoCompila_NingunSistemaCambia_NiSeRespalda()
        {
            foreach (var repo in new[] { _e.Repositorio, _e.RepositorioIdi })
            {
                repo.EscribirWeb("index.html", "version 2");
                repo.Commit("v2");
            }
            _e.RepositorioIdi.EscribirProyecto(queCompile: false);
            _e.RepositorioIdi.Commit("v2 rota en IDI");

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.SolicitudAmbosSistemas());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("[IDI] Build"));
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 1"), "SIT compiló bien pero no se despliega sin IDI");
            Assert.That(_e.LeerDestinoIdi("index.html"), Is.EqualTo("version 1"));
            Assert.That(_e.AlmacenRespaldos.Listar(), Is.Empty);
        }

        [Test]
        public void ConAmbosCorrectos_SeDesplieganLosDosYSeRespaldanLosDos()
        {
            foreach (var repo in new[] { _e.Repositorio, _e.RepositorioIdi })
            {
                repo.EscribirWeb("index.html", "version 2");
                repo.Commit("v2");
            }

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.SolicitudAmbosSistemas());

            Assert.That(resultado.IsSuccess, Is.True, resultado.Error);
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 2"));
            Assert.That(_e.LeerDestinoIdi("index.html"), Is.EqualTo("version 2"));
            Assert.That(_e.AlmacenRespaldos.Listar().Select(r => r.SistemaCodigo).OrderBy(c => c), Is.EqualTo(new[] { "IDI", "SIT" }));
        }
    }
}
