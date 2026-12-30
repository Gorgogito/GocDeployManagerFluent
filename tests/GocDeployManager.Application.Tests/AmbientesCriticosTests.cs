using GocDeployManager.Application.Deploy;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class AmbientesCriticosTests
    {
        [TestCase("Producción")]
        [TestCase("produccion")]
        [TestCase("  PRODUCCIÓN ")]
        public void EsCritico_IgnoraMayusculasTildesYEspacios(string nombre) =>
            Assert.That(new AmbientesCriticos(new[] { "Producción" }).EsCritico(nombre), Is.True);

        [TestCase("Desarrollo")]
        [TestCase("Testing")]
        [TestCase("")]
        [TestCase(null)]
        public void EsCritico_FalsoParaOtrosAmbientes(string nombre) =>
            Assert.That(new AmbientesCriticos(new[] { "Producción" }).EsCritico(nombre), Is.False);

        [Test]
        public void SinConfiguracion_NingunAmbienteEsCritico() =>
            Assert.That(new AmbientesCriticos(null).EsCritico("Producción"), Is.False);

        [Test]
        public void SePuedenConfigurarVarios()
        {
            var criticos = new AmbientesCriticos(new[] { "Producción", "PRE", " " });
            Assert.That(criticos.EsCritico("pre"), Is.True);
            Assert.That(criticos.EsCritico("Testing"), Is.False);
        }

        [TestCase("Producción", "Producción", true)]
        [TestCase("produccion", "Producción", true)]
        [TestCase("Produccion ", "Producción", true)]
        [TestCase("Prod", "Producción", false)]
        [TestCase("", "Producción", false)]
        [TestCase(null, "Producción", false)]
        public void Coincide_ComparaLoEscritoConElNombre(string escrito, string ambiente, bool esperado) =>
            Assert.That(AmbientesCriticos.Coincide(escrito, ambiente), Is.EqualTo(esperado));
    }
}
