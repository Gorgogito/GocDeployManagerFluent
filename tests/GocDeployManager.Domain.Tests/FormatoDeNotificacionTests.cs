using System;
using GocDeployManager.Domain.Entities;
using GocDeployManager.Domain.Notificaciones;
using NUnit.Framework;

namespace GocDeployManager.Domain.Tests
{
    [TestFixture]
    public class FormatoDeNotificacionTests
    {
        private static Despliegue Exitoso(string goc = "GOC-00123", string ambiente = "Producción") =>
            Despliegue.RegistrarExitoso("ana", "ana.win", "PC-01", goc, "feature/" + goc, ambiente, new[] { "SIT", "IDI" },
                TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(12), "Respaldos previos: SIT = 20261230-101500-000");

        private static Despliegue Fallido(string error) =>
            Despliegue.RegistrarFallido("ana", "ana.win", "PC-01", "GOC-00123", "feature/GOC-00123", "Producción", new[] { "SIT" },
                TimeSpan.Zero, TimeSpan.Zero, error, null);

        [Test]
        public void Titulo_DeUnDespliegueExitoso_DiceGocYAmbiente()
        {
            Assert.That(FormatoDeNotificacion.Titulo(Exitoso()), Is.EqualTo("Despliegue exitoso: GOC-00123 en Producción"));
            Assert.That(FormatoDeNotificacion.Asunto(Exitoso()), Does.StartWith("[GOC Deploy] "));
        }

        [Test]
        public void Titulo_DeUnDespliegueFallido_LoDiceEnMayusculas()
        {
            Assert.That(FormatoDeNotificacion.Titulo(Fallido("x")), Is.EqualTo("Despliegue FALLIDO: GOC-00123 en Producción"));
        }

        [Test]
        public void Titulo_DeUnaReversion_ListaLosSistemas_NoElFalsoGoc()
        {
            var reversion = Despliegue.RegistrarExitoso("ana", "ana.win", "PC-01", Despliegue.EtiquetaReversion, "Respaldo 1", "Producción",
                new[] { "SIT" }, TimeSpan.Zero, TimeSpan.Zero, null);

            Assert.That(FormatoDeNotificacion.Titulo(reversion), Is.EqualTo("Reversión exitosa: SIT en Producción"));
        }

        [Test]
        public void Cuerpo_IncluyeLosDatosClave()
        {
            var cuerpo = FormatoDeNotificacion.Cuerpo(Exitoso());

            Assert.That(cuerpo, Does.Contain("Ambiente: Producción").And.Contain("Sistemas: SIT, IDI").And.Contain("Usuario: ana")
                .And.Contain("Equipo: PC-01").And.Contain("compilación 00:01:15, despliegue 00:00:12")
                .And.Contain("Respaldos previos: SIT = 20261230-101500-000"));
            Assert.That(cuerpo, Does.Not.Contain("Error:"), "un despliegue exitoso no lleva línea de error");
        }

        [Test]
        public void Error_SoloLlevaLaPrimeraLinea_YEstaAcotado()
        {
            var largo = "falló el build " + new string('x', 2000) + "\r\nsegunda línea con detalle interno";

            var resumen = FormatoDeNotificacion.ResumenError(largo);

            Assert.That(resumen, Does.Not.Contain("segunda línea"));
            Assert.That(resumen.Length, Is.LessThanOrEqualTo(601));
            Assert.That(FormatoDeNotificacion.Cuerpo(Fallido(largo)), Does.Contain("Error: falló el build"));
        }

        [TestCase("fatal: https://ana:SuperSecreta@bitbucket.org/org/repo.git", "SuperSecreta")]
        [TestCase("Server=x;Database=d;Password=Clave123;Trusted=1", "Clave123")]
        [TestCase("Server=x;Pwd=Clave123", "Clave123")]
        public void Error_NuncaMuestraContrasenas(string error, string secreto)
        {
            var cuerpo = FormatoDeNotificacion.Cuerpo(Fallido(error));

            Assert.That(cuerpo, Does.Not.Contain(secreto));
            Assert.That(cuerpo, Does.Contain("********"));
        }

        [Test]
        public void Enmascarar_DejaIntactoUnTextoSinSecretos()
        {
            Assert.That(FormatoDeNotificacion.Enmascarar("https://bitbucket.org/org/repo.git"), Is.EqualTo("https://bitbucket.org/org/repo.git"));
            Assert.That(FormatoDeNotificacion.Enmascarar(null), Is.Null);
        }
    }
}
