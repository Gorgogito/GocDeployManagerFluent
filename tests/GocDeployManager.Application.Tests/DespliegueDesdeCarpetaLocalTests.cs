using System;
using System.Collections.Generic;
using System.IO;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class DespliegueDesdeCarpetaLocalTests
    {
        private readonly Sistema _sit = new Sistema("SIT", "SIT");
        private readonly Sistema _idi = new Sistema("IDI", "IDI");

        private Mock<IGitClient> _git;
        private Mock<IMsBuildRunner> _msbuild;
        private Mock<IFileDeployer> _deployer;
        private Mock<ISistemaRepository> _sistemas;
        private Mock<IDeployHistoryRepository> _historial;
        private Mock<IRespaldoStore> _respaldos;
        private DeploymentOrchestrator _orquestador;
        private Ambiente _ambiente;
        private Despliegue _registrado;
        private string _raiz;

        [SetUp]
        public void SetUp()
        {
            _git = new Mock<IGitClient>(MockBehavior.Strict); // cualquier uso de git hace fallar el test
            _msbuild = new Mock<IMsBuildRunner>();
            _deployer = new Mock<IFileDeployer>();
            _sistemas = new Mock<ISistemaRepository>();
            _historial = new Mock<IDeployHistoryRepository>();
            _respaldos = new Mock<IRespaldoStore>();
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok<Respaldo>(null));
            _historial.Setup(h => h.Registrar(It.IsAny<Despliegue>())).Callback<Despliegue>(d => _registrado = d);
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Returns(new List<string>());

            _orquestador = new DeploymentOrchestrator(
                _git.Object, _msbuild.Object, _deployer.Object, _sistemas.Object, exclusiones.Object,
                _historial.Object, _respaldos.Object, Bloqueos.Libre().Object, Entornos.Correcto().Object, new Mock<IAppLogger>().Object);

            foreach (var sistema in new[] { _sit, _idi })
            {
                var configuracion = new ConfiguracionSistema(sistema, "https://bitbucket.org/org/repo.git", "Salida",
                    new SecuenciaDeBuild(sistema, new[] { new PasoDeBuild(1, "Proyecto") }));
                _sistemas.Setup(s => s.ObtenerConfiguracion(sistema)).Returns(Result.Ok(configuracion));
            }

            _ambiente = new Ambiente("Desarrollo", new[]
            {
                new AmbienteSistema(_sit, @"\\servidor\SIT"),
                new AmbienteSistema(_idi, @"\\servidor\IDI"),
            });

            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Ok("ok"));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Returns(Result.Ok());

            _raiz = Path.Combine(Path.GetTempPath(), "goc-local-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_raiz, "sit", "Proyecto"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_raiz, recursive: true);

        private SolicitudDespliegue Solicitud(params (Sistema sistema, string carpeta)[] elegidos)
        {
            var carpetas = new Dictionary<string, string>();
            var sistemas = new List<Sistema>();
            foreach (var (sistema, carpeta) in elegidos)
            {
                sistemas.Add(sistema);
                carpetas[sistema.Codigo] = carpeta;
            }

            return new SolicitudDespliegue(_ambiente, sistemas, carpetas, "jtorres", "jtorres.win", "LAPTOP-01");
        }

        [Test]
        public void CompilaYCopiaDesdeLaCarpetaSinUsarGit_YLoRegistra()
        {
            var carpeta = Path.Combine(_raiz, "sit");

            // Con comillas, como queda al pegar "Copiar como ruta de acceso".
            var resultado = _orquestador.EjecutarDespliegue(Solicitud((_sit, $"\"{carpeta}\"")));

            Assert.That(resultado.IsSuccess, Is.True, resultado.Error);
            _msbuild.Verify(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), carpeta, It.IsAny<Action<string>>()), Times.Once);
            _deployer.Verify(d => d.Copiar(Path.Combine(carpeta, "Salida"), @"\\servidor\SIT",
                It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()), Times.Once);
            Assert.That(_registrado.Goc, Is.EqualTo("Carpeta local"));
            Assert.That(_registrado.Observaciones, Does.Contain(carpeta));
        }

        [TestCase("no-existe")]
        [TestCase("")]
        [TestCase("sin-proyecto")]
        public void CarpetaInvalidaEnUnSistema_NoDespliegaNinguno(string segunda)
        {
            Directory.CreateDirectory(Path.Combine(_raiz, "sin-proyecto"));
            var carpetaIdi = segunda.Length == 0 ? segunda : Path.Combine(_raiz, segunda);

            var resultado = _orquestador.EjecutarDespliegue(
                Solicitud((_sit, Path.Combine(_raiz, "sit")), (_idi, carpetaIdi)));

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("IDI"));
            _msbuild.VerifyNoOtherCalls();
            _deployer.VerifyNoOtherCalls();
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
        }
    }
}
