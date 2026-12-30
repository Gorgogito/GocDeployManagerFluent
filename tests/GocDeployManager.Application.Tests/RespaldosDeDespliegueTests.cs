using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class RespaldosDeDespliegueTests
    {
        private readonly Sistema _sit = new Sistema("SIT", "SIT");
        private Mock<IGitClient> _git;
        private Mock<IMsBuildRunner> _msbuild;
        private Mock<IFileDeployer> _deployer;
        private Mock<IRespaldoStore> _respaldos;
        private Mock<IDeployHistoryRepository> _historial;
        private DeploymentOrchestrator _orquestador;
        private Despliegue _registrado;
        private Ambiente _ambiente;

        [SetUp]
        public void SetUp()
        {
            _git = new Mock<IGitClient>();
            _msbuild = new Mock<IMsBuildRunner>();
            _deployer = new Mock<IFileDeployer>();
            _respaldos = new Mock<IRespaldoStore>();
            _historial = new Mock<IDeployHistoryRepository>();
            _historial.Setup(h => h.Registrar(It.IsAny<Despliegue>())).Callback<Despliegue>(d => _registrado = d);

            var sistemas = new Mock<ISistemaRepository>();
            var configuracion = new ConfiguracionSistema(_sit, "https://bitbucket.org/org/sit.git", "Salida",
                new SecuenciaDeBuild(_sit, new[] { new PasoDeBuild(1, "Proyecto") }));
            sistemas.Setup(s => s.ObtenerConfiguracion(_sit)).Returns(Result.Ok(configuracion));
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Returns(new List<string>());

            _git.Setup(g => g.ClonarORama(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Ok());
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>())).Returns(Result.Ok("ok"));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Returns(Result.Ok());

            _orquestador = new DeploymentOrchestrator(_git.Object, _msbuild.Object, _deployer.Object, sistemas.Object,
                exclusiones.Object, _historial.Object, _respaldos.Object, Bloqueos.Libre().Object, Entornos.Correcto().Object, new Mock<IAppLogger>().Object, respaldosAConservar: 3);

            _ambiente = new Ambiente("Produccion", new[] { new AmbienteSistema(_sit, @"\\srv\SIT") });
        }

        private SolicitudDespliegue Solicitud() => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Goc.Crear("GOC-00001").Value), _ambiente, new[] { _sit },
            "jtorres", "jtorres.win", "PC-01", "bb", "clave", @"C:\Clonado");

        private static Respaldo UnRespaldo() => new Respaldo("20261230-101500-000", DateTime.Now, "Produccion", "SIT", @"\\srv\SIT",
            "GOC-00001", "jtorres", 12, 4096, @"C:\Respaldos\x.zip");

        [Test]
        public void SeRespaldaAntesDeCopiar_YSeRegistraElIdEnElHistorial()
        {
            var orden = new List<string>();
            _respaldos.Setup(r => r.Crear("Produccion", "SIT", @"\\srv\SIT", "GOC-00001", "jtorres"))
                .Callback(() => orden.Add("respaldo")).Returns(Result.Ok(UnRespaldo()));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Callback(() => orden.Add("copia")).Returns(Result.Ok());

            var resultado = _orquestador.EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(orden, Is.EqualTo(new[] { "respaldo", "copia" }));
            Assert.That(_registrado.Observaciones, Does.Contain("SIT = 20261230-101500-000"));
            _respaldos.Verify(r => r.Depurar("Produccion", "SIT", 3), Times.Once);
        }

        [Test]
        public void SiElRespaldoFalla_NoSeCopiaNada_YElDespliegueQuedaFallido()
        {
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Fail<Respaldo>("archivo bloqueado"));

            var resultado = _orquestador.EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            _deployer.Verify(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()), Times.Never);
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(_registrado.Errores, Does.Contain("Respaldo").And.Contain("archivo bloqueado"));
        }

        [Test]
        public void SiNoHayContenidoPrevio_SeDespliegaSinRespaldoNiDepuracion()
        {
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok<Respaldo>(null));

            var resultado = _orquestador.EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(_registrado.Observaciones, Is.Null);
            _respaldos.Verify(r => r.Depurar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);
        }

        [Test]
        public void SiLaCopiaFalla_ElFalloTambienIndicaQueRespaldoUsar()
        {
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok(UnRespaldo()));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Returns(Result.Fail("sin acceso"));

            _orquestador.EjecutarDespliegue(Solicitud());

            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(_registrado.Observaciones, Does.Contain("20261230-101500-000"));
        }

        // ---------- RespaldoService (reversión) ----------

        private RespaldoService Servicio() => new RespaldoService(_respaldos.Object, _deployer.Object,
            Mock.Of<IExclusionRulesRepository>(r => r.ObtenerPatrones() == new List<string> { "web.config" }),
            _historial.Object, Bloqueos.Libre().Object, new Mock<IAppLogger>().Object, Path.Combine(Path.GetTempPath(), "GocDeployManagerTests"));

        [Test]
        public void Restaurar_RespaldaElEstadoActual_Restaura_YRegistraLaReversion()
        {
            var orden = new List<string>();
            var respaldo = UnRespaldo();
            _respaldos.Setup(r => r.ExtraerA(respaldo, It.IsAny<string>())).Callback(() => orden.Add("extraer")).Returns(Result.Ok());
            _respaldos.Setup(r => r.Crear("Produccion", "SIT", @"\\srv\SIT", RespaldoService.EtiquetaReversion, "jtorres"))
                .Callback(() => orden.Add("respaldo-actual")).Returns(Result.Ok(UnRespaldo()));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), @"\\srv\SIT", It.Is<IReadOnlyList<string>>(p => p.Contains("web.config")), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Callback(() => orden.Add("copia")).Returns(Result.Ok());

            var resultado = Servicio().Restaurar(respaldo, "jtorres", "jtorres.win", "PC-01");

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(orden, Is.EqualTo(new[] { "extraer", "respaldo-actual", "copia" }));
            Assert.That(_registrado.Goc, Is.EqualTo(RespaldoService.EtiquetaReversion));
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
            Assert.That(_registrado.Observaciones, Does.Contain(respaldo.Id));
        }

        [Test]
        public void Restaurar_SiElRespaldoNoSePuedeLeer_NoTocaElAmbiente()
        {
            var respaldo = UnRespaldo();
            _respaldos.Setup(r => r.ExtraerA(respaldo, It.IsAny<string>())).Returns(Result.Fail("zip dañado"));

            var resultado = Servicio().Restaurar(respaldo, "jtorres", "jtorres.win", "PC-01");

            Assert.That(resultado.IsFailure, Is.True);
            _respaldos.Verify(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _deployer.Verify(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()), Times.Never);
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
        }

        [Test]
        public void Restaurar_SiNoSePuedeRespaldarElEstadoActual_NoRevierte()
        {
            var respaldo = UnRespaldo();
            _respaldos.Setup(r => r.ExtraerA(respaldo, It.IsAny<string>())).Returns(Result.Ok());
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Fail<Respaldo>("sin espacio"));

            var resultado = Servicio().Restaurar(respaldo, "jtorres", "jtorres.win", "PC-01");

            Assert.That(resultado.IsFailure, Is.True);
            _deployer.Verify(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()), Times.Never);
        }
    }
}
