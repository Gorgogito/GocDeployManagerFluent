using System;
using System.Threading;
using System.Threading.Tasks;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Infrastructure.SqlServer;
using Microsoft.Data.SqlClient;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class SqlServerBloqueoDespliegueTests
    {
        private BaseDeDatosSqlServerDePrueba _bd;

        [SetUp] public void SetUp() => _bd = new BaseDeDatosSqlServerDePrueba();
        [TearDown] public void TearDown() => _bd.Dispose();

        [Test]
        public void Adquirir_SegundoOperadorEnElMismoAmbiente_QuedaOcupadoYVeQuienLoTiene()
        {
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion);

            using (var primero = bloqueo.Adquirir("Produccion", "ana", "PC-01"))
            using (var segundo = bloqueo.Adquirir("Produccion", "luis", "PC-02"))
            {
                Assert.That(primero.Estado, Is.EqualTo(EstadoBloqueo.Adquirido));
                Assert.That(segundo.Estado, Is.EqualTo(EstadoBloqueo.Ocupado));
                Assert.That(segundo.Mensaje, Does.Contain("ana").And.Contain("PC-01").And.Contain("Produccion"));
            }
        }

        [Test]
        public void Adquirir_AmbientesDistintos_NoSeBloqueanEntreSi()
        {
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion);

            using (var prod = bloqueo.Adquirir("Produccion", "ana", "PC-01"))
            using (var test = bloqueo.Adquirir("Testing", "luis", "PC-02"))
            {
                Assert.That(prod.Estado, Is.EqualTo(EstadoBloqueo.Adquirido));
                Assert.That(test.Estado, Is.EqualTo(EstadoBloqueo.Adquirido));
            }
        }

        [Test]
        public void Liberar_PermiteQueOtroOperadorTomeElAmbiente_YLiberarDosVecesEsInocuo()
        {
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion);

            var primero = bloqueo.Adquirir("Produccion", "ana", "PC-01");
            primero.Dispose();
            primero.Dispose();

            using (var segundo = bloqueo.Adquirir("Produccion", "luis", "PC-02"))
                Assert.That(segundo.Estado, Is.EqualTo(EstadoBloqueo.Adquirido));
        }

        [Test]
        public void Adquirir_DuenoSinLatido_SeConsideraCaidoYSeTomaElAmbiente()
        {
            // Latido cada 1 h y vencimiento de 1 s: simula una aplicación cerrada a la fuerza sin liberar.
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion, TimeSpan.FromHours(1), TimeSpan.FromSeconds(1));

            var caido = bloqueo.Adquirir("Produccion", "ana", "PC-01"); // nunca se libera
            Thread.Sleep(2500);

            using (var nuevo = bloqueo.Adquirir("Produccion", "luis", "PC-02"))
                Assert.That(nuevo.Estado, Is.EqualTo(EstadoBloqueo.Adquirido));
            GC.KeepAlive(caido);
        }

        [Test]
        public void Latido_MantieneVivoElBloqueoDeUnDespliegueLargo()
        {
            // Vencimiento 2 s con latido cada 0,5 s: tras 4 s sigue siendo del primer operador.
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2));

            using (var primero = bloqueo.Adquirir("Produccion", "ana", "PC-01"))
            {
                Thread.Sleep(4000);
                using (var otro = bloqueo.Adquirir("Produccion", "luis", "PC-02"))
                    Assert.That(otro.Estado, Is.EqualTo(EstadoBloqueo.Ocupado));
            }
        }

        [Test]
        public void Adquirir_VariosOperadoresAlMismoTiempo_SoloUnoLoConsigue()
        {
            var bloqueo = new SqlServerBloqueoDespliegue(_bd.CadenaConexion);
            // La tabla se crea en el primer uso: se prepara antes para medir solo la carrera por el ambiente.
            bloqueo.Adquirir("Preparacion", "x", "x").Dispose();

            var inicio = new ManualResetEventSlim(false);
            var tareas = new Task<ResultadoBloqueo>[8];
            for (var i = 0; i < tareas.Length; i++)
            {
                var n = i;
                tareas[i] = Task.Run(() => { inicio.Wait(); return bloqueo.Adquirir("Produccion", "op" + n, "PC-" + n); });
            }
            inicio.Set();
            Task.WaitAll(tareas);

            try
            {
                var adquiridos = 0;
                foreach (var t in tareas)
                {
                    Assert.That(t.Result.Estado, Is.Not.EqualTo(EstadoBloqueo.NoDisponible), t.Result.Mensaje);
                    if (t.Result.Estado == EstadoBloqueo.Adquirido) adquiridos++;
                }
                Assert.That(adquiridos, Is.EqualTo(1));
            }
            finally
            {
                foreach (var t in tareas) t.Result.Dispose();
            }
        }

        [Test]
        public void Adquirir_SiLaBaseNoEsAccesible_EstadoNoDisponible()
        {
            var bloqueo = new SqlServerBloqueoDespliegue(@"Server=(localdb)\MSSQLLocalDB;Database=NoExiste_" + Guid.NewGuid().ToString("N") + ";Integrated Security=true;Connect Timeout=3;");

            using (var r = bloqueo.Adquirir("Produccion", "ana", "PC-01"))
            {
                Assert.That(r.Estado, Is.EqualTo(EstadoBloqueo.NoDisponible));
                Assert.That(r.Mensaje, Does.Contain("DespliegueEnCurso"));
            }
        }
    }
}
