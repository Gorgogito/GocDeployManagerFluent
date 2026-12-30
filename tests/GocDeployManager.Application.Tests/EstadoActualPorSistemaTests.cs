using System;
using System.Collections.Generic;
using GocDeployManager.Application.Historial;
using GocDeployManager.Domain.Entities;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    [TestFixture]
    public class EstadoActualPorSistemaTests
    {
        private static readonly DateTime Base = new DateTime(2026, 12, 20, 10, 0, 0);

        private static Despliegue Ok(int dias, string goc, params string[] sistemas) => Crear(true, dias, goc, sistemas);
        private static Despliegue Mal(int dias, string goc, params string[] sistemas) => Crear(false, dias, goc, sistemas);

        private static Despliegue Crear(bool exito, int dias, string goc, string[] sistemas)
        {
            var fecha = Base.AddDays(dias);
            return exito
                ? Despliegue.RegistrarExitoso("ana", "ana.win", "PC", goc, "r", "Producción", sistemas, TimeSpan.Zero, TimeSpan.Zero, null, fecha)
                : Despliegue.RegistrarFallido("ana", "ana.win", "PC", goc, "r", "Producción", sistemas, TimeSpan.Zero, TimeSpan.Zero, "boom", null, fecha);
        }

        [Test]
        public void SinHistorial_ElSistemaNoTieneDespliegues()
        {
            var estado = CalculadorEstadoActual.Calcular(new List<Despliegue>(), new[] { "SIT" });

            Assert.That(estado["SIT"].UltimoExitoso, Is.Null);
            Assert.That(estado["SIT"].Descripcion(), Is.EqualTo("Sin despliegues registrados"));
        }

        [Test]
        public void ElActualEsElUltimoExitosoDeEseSistema_AunqueOtrosSistemasTenganDespliegues_MasNuevos()
        {
            var historial = new[] { Ok(0, "GOC-1", "SIT", "IDI"), Ok(1, "GOC-2", "IDI"), Ok(2, "GOC-3", "SIT") };

            var estado = CalculadorEstadoActual.Calcular(historial, new[] { "SIT", "IDI" });

            Assert.That(estado["SIT"].UltimoExitoso.Goc, Is.EqualTo("GOC-3"));
            Assert.That(estado["IDI"].UltimoExitoso.Goc, Is.EqualTo("GOC-2"));
        }

        [Test]
        public void UnFalloMasRecienteQueElExitoso_SeSenala()
        {
            var estado = CalculadorEstadoActual.Calcular(new[] { Ok(0, "GOC-1", "SIT"), Mal(1, "GOC-2", "SIT") }, new[] { "SIT" });

            Assert.That(estado["SIT"].UltimoExitoso.Goc, Is.EqualTo("GOC-1"));
            Assert.That(estado["SIT"].FalloPosterior.Goc, Is.EqualTo("GOC-2"));
            Assert.That(estado["SIT"].Descripcion(), Does.Contain("Actual: GOC-1").And.Contain("el último intento falló (GOC-2"));
        }

        [Test]
        public void UnFalloAnteriorAlExitoso_NoSeSenala()
        {
            var estado = CalculadorEstadoActual.Calcular(new[] { Mal(0, "GOC-1", "SIT"), Ok(1, "GOC-2", "SIT") }, new[] { "SIT" });

            Assert.That(estado["SIT"].FalloPosterior, Is.Null);
        }

        [Test]
        public void SoloFallos_ElSistemaSigueSinDespliegueExitoso_PeroConElAviso()
        {
            var estado = CalculadorEstadoActual.Calcular(new[] { Mal(0, "GOC-1", "SIT") }, new[] { "SIT" });

            Assert.That(estado["SIT"].UltimoExitoso, Is.Null);
            Assert.That(estado["SIT"].Descripcion(), Does.StartWith("Sin despliegues registrados").And.Contain("falló"));
        }

        [Test]
        public void UnaReversionExitosaCuentaComoElEstadoActual()
        {
            var historial = new[] { Ok(0, "GOC-1", "SIT"), Ok(1, Despliegue.EtiquetaReversion, "SIT") };

            var estado = CalculadorEstadoActual.Calcular(historial, new[] { "SIT" });

            Assert.That(estado["SIT"].EsReversion, Is.True);
            Assert.That(estado["SIT"].Descripcion(), Does.StartWith("Revertido"));
        }

        [Test]
        public void ElCodigoDelSistemaNoDistingueMayusculas()
        {
            var estado = CalculadorEstadoActual.Calcular(new[] { Ok(0, "GOC-1", "SIT") }, new[] { "sit" });

            Assert.That(estado["SIT"].UltimoExitoso.Goc, Is.EqualTo("GOC-1"));
        }
    }
}
