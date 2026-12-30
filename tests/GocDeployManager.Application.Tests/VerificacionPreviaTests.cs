using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class VerificacionPreviaTests
    {
        private const long Gb = 1024L * 1024 * 1024;
        private readonly Sistema _sit = new Sistema("SIT", "SIT");
        private readonly Sistema _idi = new Sistema("IDI", "IDI");
        private Mock<IGitClient> _git;
        private Mock<IMsBuildRunner> _msbuild;
        private Mock<IFileDeployer> _deployer;
        private Mock<IRespaldoStore> _respaldos;
        private Mock<IDeployHistoryRepository> _historial;
        private Mock<IVerificadorEntorno> _entorno;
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
            _entorno = Entornos.Correcto();

            _git.Setup(g => g.ClonarORama(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Ok());
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>())).Returns(Result.Ok("ok"));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Returns(Result.Ok());
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok<Respaldo>(null));

            _ambiente = new Ambiente("Produccion", new[]
            {
                new AmbienteSistema(_sit, @"\\srv\SIT"),
                new AmbienteSistema(_idi, @"\\srv\IDI"),
            });
        }

        private DeploymentOrchestrator Orquestador(long espacioMinimo = 500L * 1024 * 1024)
        {
            var sistemas = new Mock<ISistemaRepository>();
            foreach (var s in new[] { _sit, _idi })
                sistemas.Setup(r => r.ObtenerConfiguracion(s)).Returns(Result.Ok(new ConfiguracionSistema(s, "https://bitbucket.org/org/r.git", "Salida",
                    new SecuenciaDeBuild(s, new[] { new PasoDeBuild(1, "Proyecto") }))));
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Returns(new List<string>());

            return new DeploymentOrchestrator(_git.Object, _msbuild.Object, _deployer.Object, sistemas.Object, exclusiones.Object,
                _historial.Object, _respaldos.Object, Bloqueos.Libre().Object, _entorno.Object, new Mock<IAppLogger>().Object,
                espacioMinimoBytes: espacioMinimo);
        }

        private SolicitudDespliegue Solicitud(params Sistema[] sistemas) => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Goc.Crear("GOC-00001").Value), _ambiente, sistemas.Length > 0 ? sistemas : new[] { _sit },
            "ana", "ana.win", "PC-01", "bb", "clave", @"C:\Clonado");

        private void NadaSeTocoSinClonarNiCompilarNiCopiar()
        {
            _git.VerifyNoOtherCalls();
            _msbuild.VerifyNoOtherCalls();
            _deployer.VerifyNoOtherCalls();
            _respaldos.VerifyNoOtherCalls();
        }

        [Test]
        public void TodoCorrecto_SeDespliegaNormalmente()
        {
            var resultado = Orquestador().EjecutarDespliegue(Solicitud(_sit, _idi));

            Assert.That(resultado.IsSuccess, Is.True);
            _entorno.Verify(v => v.VerificarCarpetaEscribible(@"\\srv\SIT"), Times.Once);
            _entorno.Verify(v => v.VerificarCarpetaEscribible(@"\\srv\IDI"), Times.Once);
        }

        [Test]
        public void SiGitNoEstaDisponible_FallaAntesDeClonar_YQuedaEnElHistorial()
        {
            _entorno.Setup(v => v.VerificarGit()).Returns(Result.Fail("No se encontró git"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.StartWith("Verificación previa:").And.Contain("No se encontró git"));
            NadaSeTocoSinClonarNiCompilarNiCopiar();
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
        }

        [Test]
        public void SiUnDestinoNoSePuedeEscribir_NoSeTocaNingunSistema_AunqueElPrimeroEsteBien()
        {
            _entorno.Setup(v => v.VerificarCarpetaEscribible(@"\\srv\IDI")).Returns(Result.Fail(@"No se puede escribir en '\\srv\IDI'"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud(_sit, _idi));

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain(@"\\srv\IDI"));
            NadaSeTocoSinClonarNiCompilarNiCopiar(); // ni siquiera SIT, cuyo destino sí era válido
        }

        [Test]
        public void SeInformanTodosLosProblemasJuntos()
        {
            _entorno.Setup(v => v.VerificarGit()).Returns(Result.Fail("git no responde"));
            _entorno.Setup(v => v.VerificarMsBuild()).Returns(Result.Fail("falta MSBuild"));
            _entorno.Setup(v => v.VerificarCarpetaEscribible(@"\\srv\SIT")).Returns(Result.Fail("destino SIT sin permiso"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.Error, Does.Contain("git no responde").And.Contain("falta MSBuild").And.Contain("destino SIT sin permiso"));
        }

        [Test]
        public void SiHayPocoEspacioEnElDestino_Falla()
        {
            _entorno.Setup(v => v.ObtenerEspacioLibre(@"\\srv\SIT")).Returns(100L * 1024 * 1024);

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("Poco espacio").And.Contain("100 MB").And.Contain("500 MB"));
            NadaSeTocoSinClonarNiCompilarNiCopiar();
        }

        [Test]
        public void SiNoSePuedeSaberElEspacio_SoloAdvierteYContinua()
        {
            _entorno.Setup(v => v.ObtenerEspacioLibre(It.IsAny<string>())).Returns((long?)null);
            var mensajes = new List<MensajeSalidaDespliegue>();

            var resultado = Orquestador().EjecutarDespliegue(Solicitud(), new Sincrono(mensajes));

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(mensajes.Any(m => m.Nivel == NivelMensajeSalida.Warning && m.Texto.Contains("espacio libre")), Is.True);
        }

        [Test]
        public void ConEspacioMinimoCero_NoSeConsultaElEspacio()
        {
            var resultado = Orquestador(espacioMinimo: 0).EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsSuccess, Is.True);
            _entorno.Verify(v => v.ObtenerEspacioLibre(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void DesdeCarpetaLocal_NoSeExigeGitNiCarpetaDeClonado()
        {
            _entorno.Setup(v => v.VerificarGit()).Returns(Result.Fail("sin git"));
            var carpeta = System.IO.Path.GetTempPath().TrimEnd('\\');
            // Carpeta local inexistente fallaría por su propia validación; aquí se comprueba solo que no se pida git.
            var solicitud = new SolicitudDespliegue(_ambiente, new[] { _sit }, new Dictionary<string, string> { ["SIT"] = carpeta }, "ana", "ana.win", "PC-01");

            Orquestador().EjecutarDespliegue(solicitud);

            _entorno.Verify(v => v.VerificarGit(), Times.Never);
            _entorno.Verify(v => v.VerificarCarpetaEscribible(@"C:\Clonado"), Times.Never);
        }

        private sealed class Sincrono : IProgress<MensajeSalidaDespliegue>
        {
            private readonly List<MensajeSalidaDespliegue> _lista;
            public Sincrono(List<MensajeSalidaDespliegue> lista) { _lista = lista; }
            public void Report(MensajeSalidaDespliegue valor) => _lista.Add(valor);
        }
    }
}
