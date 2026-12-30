using System;
using System.Collections.Generic;
using System.IO;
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
    public class BloqueoPorAmbienteTests
    {
        private readonly Sistema _sit = new Sistema("SIT", "SIT");
        private Mock<IGitClient> _git;
        private Mock<IMsBuildRunner> _msbuild;
        private Mock<IFileDeployer> _deployer;
        private Mock<IRespaldoStore> _respaldos;
        private Mock<IDeployHistoryRepository> _historial;
        private Mock<IAppLogger> _logger;
        private Ambiente _ambiente;
        private ConfiguracionSistema _configuracion;
        private Mock<ISistemaRepository> _sistemas;

        [SetUp]
        public void SetUp()
        {
            _git = new Mock<IGitClient>();
            _msbuild = new Mock<IMsBuildRunner>();
            _deployer = new Mock<IFileDeployer>();
            _respaldos = new Mock<IRespaldoStore>();
            _historial = new Mock<IDeployHistoryRepository>();
            _logger = new Mock<IAppLogger>();
            _sistemas = new Mock<ISistemaRepository>();

            _configuracion = new ConfiguracionSistema(_sit, "https://bitbucket.org/org/sit.git", "Salida",
                new SecuenciaDeBuild(_sit, new[] { new PasoDeBuild(1, "Proyecto") }));
            _sistemas.Setup(s => s.ObtenerConfiguracion(_sit)).Returns(Result.Ok(_configuracion));

            _git.Setup(g => g.ClonarORama(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Ok());
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>())).Returns(Result.Ok("ok"));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Returns(Result.Ok());
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok<Respaldo>(null));

            _ambiente = new Ambiente("Produccion", new[] { new AmbienteSistema(_sit, @"\\srv\SIT") });
        }

        private DeploymentOrchestrator Orquestador(IBloqueoDespliegue bloqueo)
        {
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Returns(new List<string>());
            return new DeploymentOrchestrator(_git.Object, _msbuild.Object, _deployer.Object, _sistemas.Object, exclusiones.Object,
                _historial.Object, _respaldos.Object, bloqueo, Entornos.Correcto().Object, _logger.Object);
        }

        private SolicitudDespliegue Solicitud() => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Goc.Crear("GOC-00001").Value), _ambiente, new[] { _sit },
            "ana", "ana.win", "PC-01", "bb", "clave", @"C:\Clonado");

        [Test]
        public void Despliegue_PideElAmbienteDeLaSolicitud_YLoLiberaAlTerminar()
        {
            var liberado = 0;
            var bloqueo = Bloqueos.Libre(() => liberado++);

            var resultado = Orquestador(bloqueo.Object).EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsSuccess, Is.True);
            bloqueo.Verify(b => b.Adquirir("Produccion", "ana", "PC-01"), Times.Once);
            Assert.That(liberado, Is.EqualTo(1));
        }

        [Test]
        public void Despliegue_SiElAmbienteEstaOcupado_NoHaceNadaYMuestraQuienLoTiene()
        {
            var mensajes = new List<MensajeSalidaDespliegue>();
            var ocupado = ResultadoBloqueo.Ocupado("El ambiente 'Produccion' está siendo desplegado por luis desde PC-02.");

            var resultado = Orquestador(Bloqueos.Con(ocupado).Object)
                .EjecutarDespliegue(Solicitud(), new Progress<MensajeSalidaDespliegue>(mensajes.Add));

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("luis").And.Contain("PC-02"));
            _git.VerifyNoOtherCalls();
            _msbuild.VerifyNoOtherCalls();
            _deployer.VerifyNoOtherCalls();
            _historial.Verify(h => h.Registrar(It.IsAny<Despliegue>()), Times.Never); // no hubo despliegue
        }

        [Test]
        public void Despliegue_SiElBloqueoNoEstaDisponible_AvisaYContinua()
        {
            var mensajes = new List<MensajeSalidaDespliegue>();
            var noDisponible = ResultadoBloqueo.NoDisponible("No se pudo verificar...");

            var resultado = Orquestador(Bloqueos.Con(noDisponible).Object).EjecutarDespliegue(Solicitud(), new SincronoProgreso(mensajes));

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(mensajes.Exists(m => m.Nivel == NivelMensajeSalida.Warning && m.Texto.StartsWith("ADVERTENCIA")), Is.True);
            _historial.Verify(h => h.Registrar(It.Is<Despliegue>(d => d.Resultado == ResultadoDespliegue.Exitoso)), Times.Once);
        }

        [Test]
        public void Despliegue_LiberaElAmbienteAunqueElDespliegueFalle()
        {
            var liberado = 0;
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Fail<string>("error de compilación"));

            var resultado = Orquestador(Bloqueos.Libre(() => liberado++).Object).EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(liberado, Is.EqualTo(1));
        }

        [Test]
        public void Reversion_SiElAmbienteEstaOcupado_NoTocaNada()
        {
            var respaldo = new Respaldo("20261230-101500-000", DateTime.Now, "Produccion", "SIT", @"\\srv\SIT", "GOC-1", "ana", 3, 100, @"C:\x.zip");
            var servicio = new RespaldoService(_respaldos.Object, _deployer.Object, Mock.Of<IExclusionRulesRepository>(),
                _historial.Object, Bloqueos.Con(ResultadoBloqueo.Ocupado("ocupado por luis")).Object, _logger.Object, Path.GetTempPath());

            var resultado = servicio.Restaurar(respaldo, "ana", "ana.win", "PC-01");

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("luis"));
            _respaldos.Verify(r => r.ExtraerA(It.IsAny<Respaldo>(), It.IsAny<string>()), Times.Never);
            _deployer.VerifyNoOtherCalls();
        }

        [Test]
        public void Despliegue_SiNoSePuedenLeerLasReglasDeExclusion_NoSeTocaNada_YQuedaEnElHistorial()
        {
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Throws(new InvalidOperationException("base inaccesible"));
            var orquestador = new DeploymentOrchestrator(_git.Object, _msbuild.Object, _deployer.Object, _sistemas.Object, exclusiones.Object,
                _historial.Object, _respaldos.Object, Bloqueos.Libre().Object, Entornos.Correcto().Object, _logger.Object);

            var resultado = orquestador.EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("reglas de exclusión").And.Contain("base inaccesible"));
            _git.VerifyNoOtherCalls();
            _msbuild.VerifyNoOtherCalls();
            _deployer.VerifyNoOtherCalls();
            _respaldos.VerifyNoOtherCalls();
            _historial.Verify(h => h.Registrar(It.Is<Despliegue>(d => d.Resultado == ResultadoDespliegue.Fallido)), Times.Once);
        }

        [Test]
        public void Reversion_SiNoSePuedenLeerLasReglasDeExclusion_NoTocaElAmbiente()
        {
            var respaldo = new Respaldo("20261230-101500-000", DateTime.Now, "Produccion", "SIT", @"\\srv\SIT", "GOC-1", "ana", 3, 100, @"C:\x.zip");
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Throws(new InvalidOperationException("base inaccesible"));
            var servicio = new RespaldoService(_respaldos.Object, _deployer.Object, exclusiones.Object,
                _historial.Object, Bloqueos.Libre().Object, _logger.Object, Path.GetTempPath());

            var resultado = servicio.Restaurar(respaldo, "ana", "ana.win", "PC-01");

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("reglas de exclusión"));
            _respaldos.VerifyNoOtherCalls();
            _deployer.VerifyNoOtherCalls();
        }

        // Progress<T> publica en otro hilo; para afirmar sobre los mensajes se necesita entrega inmediata.
        private sealed class SincronoProgreso : IProgress<MensajeSalidaDespliegue>
        {
            private readonly List<MensajeSalidaDespliegue> _lista;
            public SincronoProgreso(List<MensajeSalidaDespliegue> lista) { _lista = lista; }
            public void Report(MensajeSalidaDespliegue valor) => _lista.Add(valor);
        }
    }
}
