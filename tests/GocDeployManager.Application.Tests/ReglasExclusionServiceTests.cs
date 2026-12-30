using System.Collections.Generic;
using GocDeployManager.Application.Exclusiones;
using GocDeployManager.Domain.Abstractions;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class ReglasExclusionServiceTests
    {
        private Mock<IExclusionRulesRepository> _repo;
        private Mock<IAppLogger> _logger;
        private ReglasExclusionService _servicio;

        [SetUp]
        public void SetUp()
        {
            _repo = new Mock<IExclusionRulesRepository>();
            _repo.Setup(r => r.ObtenerPatrones()).Returns(new List<string> { "web.config" });
            _logger = new Mock<IAppLogger>();
            _servicio = new ReglasExclusionService(_repo.Object, _logger.Object);
        }

        [TestCase("web.config")]
        [TestCase("*.config")]
        [TestCase("appsettings.*.json")]
        [TestCase("Web?.config")]
        [TestCase("  web.config  ")]
        public void ValidarPatron_AceptaNombresDeArchivoConComodines(string patron) =>
            Assert.That(ReglasExclusionService.ValidarPatron(patron).IsSuccess, Is.True);

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("carpeta\\web.config")]
        [TestCase("carpeta/web.config")]
        [TestCase("C:\\web.config")]
        [TestCase("a|b")]
        [TestCase("\"web.config\"")]
        public void ValidarPatron_RechazaVaciosRutasYCaracteresInvalidos(string patron) =>
            Assert.That(ReglasExclusionService.ValidarPatron(patron).IsFailure, Is.True);

        [TestCase("*")]
        [TestCase("*.*")]
        [TestCase("?")]
        [TestCase("**")]
        public void ValidarPatron_RechazaPatronesQueProtegenTodoElAmbiente(string patron)
        {
            var r = ReglasExclusionService.ValidarPatron(patron);

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("cualquier archivo"));
        }

        [Test]
        public void ValidarPatron_RechazaLongitudExcesiva() =>
            Assert.That(ReglasExclusionService.ValidarPatron(new string('a', 201)).IsFailure, Is.True);

        [Test]
        public void Guardar_LimpiaEspaciosYVacios_YConservaElOrden()
        {
            IReadOnlyList<string> guardado = null;
            _repo.Setup(r => r.Guardar(It.IsAny<IReadOnlyList<string>>())).Callback<IReadOnlyList<string>>(l => guardado = l);

            var r = _servicio.Guardar(new[] { " web.config ", "", "*.pdb", "   " }, "ana");

            Assert.That(r.IsSuccess, Is.True);
            Assert.That(guardado, Is.EqualTo(new[] { "web.config", "*.pdb" }));
            _logger.Verify(l => l.Info(It.Is<string>(m => m.Contains("ana") && m.Contains("*.pdb"))), Times.Once);
        }

        [Test]
        public void Guardar_RechazaRepetidosSinDistinguirMayusculas_YNoTocaLaBase()
        {
            var r = _servicio.Guardar(new[] { "web.config", "WEB.CONFIG" }, "ana");

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("repetido"));
            _repo.Verify(x => x.Guardar(It.IsAny<IReadOnlyList<string>>()), Times.Never);
        }

        [Test]
        public void Guardar_SiUnPatronEsInvalido_NoGuardaNada()
        {
            var r = _servicio.Guardar(new[] { "web.config", "*.*" }, "ana");

            Assert.That(r.IsFailure, Is.True);
            _repo.Verify(x => x.Guardar(It.IsAny<IReadOnlyList<string>>()), Times.Never);
        }

        [Test]
        public void Guardar_ListaVacia_EsValida()
        {
            Assert.That(_servicio.Guardar(new string[0], "ana").IsSuccess, Is.True);
            _repo.Verify(x => x.Guardar(It.Is<IReadOnlyList<string>>(l => l.Count == 0)), Times.Once);
        }

        [TestCase("web.config", true)]
        [TestCase("*.config", true)]
        [TestCase("WEB.CONFIG", true)]
        [TestCase("web?config", true)]
        [TestCase("app.config", false)]
        [TestCase("*.pdb", false)]
        public void Protege_DetectaSiAlgunPatronCubreElArchivo(string patron, bool esperado) =>
            Assert.That(ReglasExclusionService.Protege(new[] { patron }, "web.config"), Is.EqualTo(esperado));

        [Test]
        public void Protege_SinPatrones_NoProtegeNada() =>
            Assert.That(ReglasExclusionService.Protege(new string[0], "web.config"), Is.False);
    }
}
