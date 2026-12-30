using System;
using System.Collections.Generic;
using System.Threading;
using GocDeployManager.Application.Notificaciones;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class NotificacionesTests
    {
        private static Despliegue Exitoso(string ambiente = "Producción") =>
            Despliegue.RegistrarExitoso("ana", "ana.win", "PC", "GOC-00001", "feature/GOC-00001", ambiente, new[] { "SIT" }, TimeSpan.Zero, TimeSpan.Zero, null);

        private static Despliegue Fallido(string ambiente = "Producción") =>
            Despliegue.RegistrarFallido("ana", "ana.win", "PC", "GOC-00001", "feature/GOC-00001", ambiente, new[] { "SIT" }, TimeSpan.Zero, TimeSpan.Zero, "boom", null);

        private static Mock<INotificadorDespliegue> Canal(string nombre, Result resultado = null)
        {
            var m = new Mock<INotificadorDespliegue>();
            m.SetupGet(c => c.Nombre).Returns(nombre);
            m.Setup(c => c.Notificar(It.IsAny<Despliegue>())).Returns(resultado ?? Result.Ok());
            return m;
        }

        // ── Política ──

        [Test]
        public void Politica_Siempre_AvisaDeExitosYFallos()
        {
            var p = new PoliticaDeNotificacion(false, null);
            Assert.That(p.Corresponde(Exitoso()), Is.True);
            Assert.That(p.Corresponde(Fallido()), Is.True);
        }

        [Test]
        public void Politica_SoloFallos_NoAvisaDeExitos()
        {
            var p = new PoliticaDeNotificacion(true, null);
            Assert.That(p.Corresponde(Exitoso()), Is.False);
            Assert.That(p.Corresponde(Fallido()), Is.True);
        }

        [Test]
        public void Politica_FiltraPorAmbiente_SinImportarMayusculasNiTildes()
        {
            var p = new PoliticaDeNotificacion(false, new[] { "produccion" });
            Assert.That(p.Corresponde(Exitoso("Producción")), Is.True);
            Assert.That(p.Corresponde(Exitoso("SIT")), Is.False);
        }

        // ── Compuesto ──

        [Test]
        public void Compuesto_EnviaPorTodosLosCanales()
        {
            var a = Canal("Correo"); var b = Canal("Teams");
            var n = new NotificadorCompuesto(new[] { a.Object, b.Object }, new PoliticaDeNotificacion(false, null), new Mock<IAppLogger>().Object);

            var r = n.Notificar(Exitoso());

            Assert.That(r.IsSuccess, Is.True);
            a.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Once);
            b.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Once);
        }

        [Test]
        public void Compuesto_UnCanalQueFalla_NoImpideQueAvisenLosDemas_YSeInformaCual()
        {
            var malo = Canal("Correo", Result.Fail("SMTP caído"));
            var bueno = Canal("Teams");
            var n = new NotificadorCompuesto(new[] { malo.Object, bueno.Object }, new PoliticaDeNotificacion(false, null), new Mock<IAppLogger>().Object);

            var r = n.Notificar(Fallido());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("Correo: SMTP caído"));
            bueno.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Once);
        }

        [Test]
        public void Compuesto_UnCanalQueLanzaExcepcion_NoRompeNada()
        {
            var roto = new Mock<INotificadorDespliegue>();
            roto.SetupGet(c => c.Nombre).Returns("Correo");
            roto.Setup(c => c.Notificar(It.IsAny<Despliegue>())).Throws(new InvalidOperationException("kaboom"));
            var bueno = Canal("Teams");
            var n = new NotificadorCompuesto(new[] { roto.Object, bueno.Object }, new PoliticaDeNotificacion(false, null), new Mock<IAppLogger>().Object);

            var r = n.Notificar(Exitoso());

            Assert.That(r.IsFailure, Is.True);
            Assert.That(r.Error, Does.Contain("kaboom"));
            bueno.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Once);
        }

        [Test]
        public void Compuesto_RespetaLaPolitica_PeroEnviarLaIgnora_ParaElMensajeDePrueba()
        {
            var canal = Canal("Correo");
            var n = new NotificadorCompuesto(new[] { canal.Object }, new PoliticaDeNotificacion(true, null), new Mock<IAppLogger>().Object);

            n.Notificar(Exitoso());
            canal.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Never);

            n.Enviar(Exitoso());
            canal.Verify(c => c.Notificar(It.IsAny<Despliegue>()), Times.Once);
        }

        // ── Segundo plano ──

        [Test]
        public void SegundoPlano_NoHaceEsperarAQuienLlama_YEsperarAguardaLaEntrega()
        {
            var libera = new ManualResetEventSlim();
            var llamado = false;
            var lento = new Mock<INotificadorDespliegue>();
            lento.SetupGet(c => c.Nombre).Returns("Correo");
            lento.Setup(c => c.Notificar(It.IsAny<Despliegue>())).Returns(() => { libera.Wait(); llamado = true; return Result.Ok(); });
            var n = new NotificadorEnSegundoPlano(lento.Object, new Mock<IAppLogger>().Object);

            var r = n.Notificar(Exitoso());

            Assert.That(r.IsSuccess, Is.True);
            Assert.That(llamado, Is.False, "devolvió antes de que terminara el envío");
            Assert.That(n.Esperar(TimeSpan.FromMilliseconds(100)), Is.False, "sigue pendiente");

            libera.Set();
            Assert.That(n.Esperar(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(llamado, Is.True);
        }

        [Test]
        public void SegundoPlano_UnaExcepcionEnElEnvio_SeRegistraYNoSeEscapa()
        {
            var roto = new Mock<INotificadorDespliegue>();
            roto.SetupGet(c => c.Nombre).Returns("Correo");
            roto.Setup(c => c.Notificar(It.IsAny<Despliegue>())).Throws(new InvalidOperationException("kaboom"));
            var logger = new Mock<IAppLogger>();
            var n = new NotificadorEnSegundoPlano(roto.Object, logger.Object);

            Assert.That(n.Notificar(Exitoso()).IsSuccess, Is.True);
            Assert.That(n.Esperar(TimeSpan.FromSeconds(5)), Is.True);

            logger.Verify(l => l.Error(It.IsAny<string>(), It.IsAny<Exception>()), Times.Once);
        }
    }
}
