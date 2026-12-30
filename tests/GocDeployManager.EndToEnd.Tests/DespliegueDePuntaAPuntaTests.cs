using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Domain.Entities;
using NUnit.Framework;

namespace GocDeployManager.EndToEnd.Tests
{
    /// <summary>
    /// Despliegues completos con herramientas reales: git clona un repositorio (local), MSBuild compila, FileDeployer copia,
    /// y el historial, las reglas de exclusión, los respaldos y el bloqueo son los de producción sobre una base LocalDB.
    /// Lo único simulado es Bitbucket, sustituido por un repositorio git en una carpeta.
    /// </summary>
    [TestFixture]
    public class DespliegueDePuntaAPuntaTests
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
            _e = new EntornoDeDespliegue();
            var r = _e.Repositorio;
            r.EscribirProyecto(queCompile: true);
            r.EscribirWeb("index.html", "version 1");
            r.EscribirWeb("viejo.html", "solo en la version 1");
            r.EscribirWeb("web.config", "config del repositorio");
            r.EscribirWeb(@"bin\app.dll", "binario v1");
            r.Commit("v1");
        }

        [TearDown]
        public void TearDown() => _e.Dispose();

        private static string Detalle(EntornoDeDespliegue e, GocDeployManager.Common.Result r) =>
            r.IsSuccess ? "" : r.Error + Environment.NewLine + string.Join(Environment.NewLine, e.Logger.Lineas);

        [Test]
        public void PrimerDespliegue_ClonaCompilaYCopia_RegistraExito_YLiberaElAmbiente()
        {
            var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud());

            Assert.That(resultado.IsSuccess, Is.True, Detalle(_e, resultado));
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 1"));
            Assert.That(_e.LeerDestino(@"bin\app.dll"), Is.EqualTo("binario v1"));
            Assert.That(_e.LeerDestino("web.config"), Is.EqualTo("config del repositorio")); // no existía: sí se copia

            var historial = _e.HistorialCompleto();
            Assert.That(historial, Has.Count.EqualTo(1));
            Assert.That(historial[0].Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
            Assert.That(historial[0].Goc, Is.EqualTo("GOC-00001"));
            Assert.That(historial[0].Ambiente, Is.EqualTo("Produccion"));
            Assert.That(historial[0].Sistemas, Is.EqualTo(new[] { "SIT" }));

            Assert.That(_e.AlmacenRespaldos.Listar(), Is.Empty, "el destino estaba vacío: no hay nada que respaldar");
            Assert.That(_e.DespliegueEnCursoRegistros(), Is.EqualTo(0), "el ambiente debe quedar libre");
        }

        [Test]
        public void SegundoDespliegue_RespetaWebConfig_ReflejaAltasYBajas_Respalda_YSePuedeRevertir()
        {
            Assert.That(_e.Orquestador.EjecutarDespliegue(_e.Solicitud()).IsSuccess, Is.True);

            // Los administradores ajustan el web.config del ambiente a mano; llega una versión 2 del código.
            _e.EscribirDestino("web.config", "config propia de produccion");
            _e.Repositorio.EscribirWeb("index.html", "version 2");
            _e.Repositorio.EscribirWeb("nuevo.html", "solo en la version 2");
            _e.Repositorio.EscribirWeb("web.config", "config del repositorio v2");
            _e.Repositorio.BorrarWeb("viejo.html");
            _e.Repositorio.Commit("v2");

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud());

            Assert.That(resultado.IsSuccess, Is.True, Detalle(_e, resultado));
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 2"));
            Assert.That(_e.ExisteEnDestino("nuevo.html"), Is.True);
            Assert.That(_e.ExisteEnDestino("viejo.html"), Is.False, "lo que ya no está en el origen se elimina");
            Assert.That(_e.LeerDestino("web.config"), Is.EqualTo("config propia de produccion"), "web.config está protegido");

            // Se respaldó lo que había justo antes y el historial lo apunta.
            var respaldo = _e.AlmacenRespaldos.Listar().Single();
            Assert.That(respaldo.Referencia, Is.EqualTo("GOC-00001"));
            Assert.That(respaldo.Archivos, Is.EqualTo(4));
            var segundo = _e.HistorialCompleto().Last();
            Assert.That(segundo.Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
            Assert.That(segundo.Observaciones, Does.Contain(respaldo.Id));

            // Reversión: vuelve a la versión 1, sigue respetando web.config y queda registrada.
            var reversion = _e.Respaldos.Restaurar(respaldo, "ana", "ana.win", "PC-01");

            Assert.That(reversion.IsSuccess, Is.True, Detalle(_e, reversion));
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 1"));
            Assert.That(_e.ExisteEnDestino("viejo.html"), Is.True);
            Assert.That(_e.ExisteEnDestino("nuevo.html"), Is.False);
            Assert.That(_e.LeerDestino("web.config"), Is.EqualTo("config propia de produccion"));

            var ultima = _e.HistorialCompleto().Last();
            Assert.That(ultima.Goc, Is.EqualTo(RespaldoService.EtiquetaReversion));
            Assert.That(ultima.Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
            Assert.That(_e.AlmacenRespaldos.Listar(), Has.Count.EqualTo(2), "la reversión respalda antes el estado que reemplaza");
            Assert.That(_e.DespliegueEnCursoRegistros(), Is.EqualTo(0));
        }

        [Test]
        public void SiLaCompilacionFalla_NoSeTocaElDestino_NiSeRespalda_YQuedaFallidoEnElHistorial()
        {
            Assert.That(_e.Orquestador.EjecutarDespliegue(_e.Solicitud()).IsSuccess, Is.True);

            _e.Repositorio.EscribirProyecto(queCompile: false);
            _e.Repositorio.EscribirWeb("index.html", "version rota");
            _e.Repositorio.Commit("v2 rota");

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("Build").And.Contain("error de compilación simulado"));
            Assert.That(_e.LeerDestino("index.html"), Is.EqualTo("version 1"), "el ambiente sigue como estaba");
            Assert.That(_e.AlmacenRespaldos.Listar(), Is.Empty, "el respaldo se toma después de compilar");

            var ultima = _e.HistorialCompleto().Last();
            Assert.That(ultima.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(ultima.Errores, Does.Contain("error de compilación simulado"));
            Assert.That(_e.DespliegueEnCursoRegistros(), Is.EqualTo(0), "un fallo también libera el ambiente");
        }

        [Test]
        public void SiLaRamaNoExiste_FallaEnElClonado_SinTocarNada()
        {
            var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud("GOC-99999"));

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("Clonado"));
            Assert.That(System.IO.Directory.Exists(_e.Destino), Is.False);
            Assert.That(_e.HistorialCompleto().Single().Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(_e.DespliegueEnCursoRegistros(), Is.EqualTo(0));
        }

        [Test]
        public void SiOtroOperadorTieneElAmbiente_NoSeHaceNada_NiSeRegistra()
        {
            using (var otro = _e.Bloqueo.Adquirir("Produccion", "luis", "PC-02"))
            {
                Assert.That(otro.Estado, Is.EqualTo(GocDeployManager.Domain.Abstractions.EstadoBloqueo.Adquirido));

                var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud());

                Assert.That(resultado.IsFailure, Is.True);
                Assert.That(resultado.Error, Does.Contain("luis").And.Contain("PC-02"));
            }

            Assert.That(System.IO.Directory.Exists(_e.Destino), Is.False);
            Assert.That(_e.HistorialCompleto(), Is.Empty);
        }

        [Test]
        public void SiElDestinoNoSePuedeEscribir_LaVerificacionPreviaFallaAntesDeClonar()
        {
            // Un archivo donde debería haber una carpeta: la ruta de destino es inaccesible.
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_e.Destino));
            System.IO.File.WriteAllText(_e.Destino, "esto es un archivo, no una carpeta");

            var resultado = _e.Orquestador.EjecutarDespliegue(_e.Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.StartWith("Verificación previa:"));
            Assert.That(System.IO.Directory.Exists(System.IO.Path.Combine(_e.RutaClonado, "SIT")), Is.False, "no se llegó a clonar");
        }
    }
}
