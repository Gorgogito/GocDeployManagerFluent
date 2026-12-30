using System;
using System.IO;
using GocDeployManager.Infrastructure.SqlServer;
using Microsoft.Data.SqlClient;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class SqlServerExclusionRulesRepositoryTests
    {
        private BaseDeDatosSqlServerDePrueba _bd;

        [SetUp] public void SetUp() => _bd = new BaseDeDatosSqlServerDePrueba();
        [TearDown] public void TearDown() => _bd.Dispose();

        private void QuitarTabla()
        {
            using (var c = new SqlConnection(_bd.CadenaConexion))
            {
                c.Open();
                using (var cmd = c.CreateCommand())
                {
                    cmd.CommandText = "DROP TABLE ReglaExclusion";
                    cmd.ExecuteNonQuery();
                }
            }
        }

        [Test]
        public void ConElEsquemaDelDba_ArrancaConWebConfig()
        {
            var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion);

            Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "web.config" }));
        }

        [Test]
        public void Guardar_ReemplazaLaListaConservandoElOrden()
        {
            var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion);

            repo.Guardar(new[] { "*.pdb", "web.config", "appsettings.*.json" });

            Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "*.pdb", "web.config", "appsettings.*.json" }));

            repo.Guardar(new[] { "web.config" });
            Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "web.config" }));
        }

        [Test]
        public void ListaVacia_SeRespetaYNoSeVuelveASembrar()
        {
            var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion);

            repo.Guardar(new string[0]);

            Assert.That(repo.ObtenerPatrones(), Is.Empty);
            Assert.That(new SqlServerExclusionRulesRepository(_bd.CadenaConexion).ObtenerPatrones(), Is.Empty);
        }

        [Test]
        public void SinTablaYSinJson_SeCreaYSeSiembraConWebConfig()
        {
            QuitarTabla();

            var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion, @"C:\no-existe\ExclusionRules.json");

            Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "web.config" }));
        }

        [Test]
        public void SinTabla_SeSiembraUnaSolaVezConElJsonHeredado_LimpiandoDuplicados()
        {
            QuitarTabla();
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var json = Path.Combine(temp.Ruta, "ExclusionRules.json");
                File.WriteAllText(json, "[ \"web.config\", \" *.pdb \", \"WEB.CONFIG\", \"\" ]");

                var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion, json);
                Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "web.config", "*.pdb" }));

                // Otro equipo con un JSON distinto no altera lo ya sembrado.
                File.WriteAllText(json, "[ \"otra.cosa\" ]");
                Assert.That(new SqlServerExclusionRulesRepository(_bd.CadenaConexion, json).ObtenerPatrones(), Is.EqualTo(new[] { "web.config", "*.pdb" }));
            }
        }

        [Test]
        public void SinTabla_ConJsonIlegible_SeSiembraConLaReglaMinima()
        {
            QuitarTabla();
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var json = Path.Combine(temp.Ruta, "ExclusionRules.json");
                File.WriteAllText(json, "{ esto no es una lista");

                Assert.That(new SqlServerExclusionRulesRepository(_bd.CadenaConexion, json).ObtenerPatrones(), Is.EqualTo(new[] { "web.config" }));
            }
        }

        [Test]
        public void Guardar_ConPatronesRepetidosSinDistinguirMayusculas_FallaYNoDejaLaListaAMedias()
        {
            var repo = new SqlServerExclusionRulesRepository(_bd.CadenaConexion);

            Assert.Throws<SqlException>(() => repo.Guardar(new[] { "a.txt", "A.TXT" }));

            Assert.That(repo.ObtenerPatrones(), Is.EqualTo(new[] { "web.config" })); // la transacción se revirtió
        }
    }
}
