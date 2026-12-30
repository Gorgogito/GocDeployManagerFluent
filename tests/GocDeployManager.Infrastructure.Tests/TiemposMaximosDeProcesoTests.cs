using System;
using System.Diagnostics;
using System.IO;
using GocDeployManager.Domain.Entities;
using GocDeployManager.Infrastructure.Build;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Infrastructure.Git;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class TiemposMaximosDeProcesoTests
    {
        // Un "ejecutable" que se queda esperando ~30 s, con ping como proceso hijo que hereda la salida:
        // si solo se matara al padre, la espera por los flujos de salida duraría los 30 s completos.
        private static string CrearProgramaLento(string carpeta, string nombre)
        {
            var ruta = Path.Combine(carpeta, nombre);
            File.WriteAllText(ruta, "@echo off\r\necho iniciando\r\nping -n 30 127.0.0.1\r\n");
            return ruta;
        }

        private static ProcessStartInfo Info(string ruta) => new ProcessStartInfo
        {
            FileName = ruta, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };

        [Test]
        public void Ejecutor_ProcesoQueTerminaATiempo_NoMarcaTimeout()
        {
            var r = EjecutorDeProcesos.Ejecutar(
                new ProcessStartInfo("cmd.exe", "/c echo hola") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true },
                null, TimeSpan.FromSeconds(30));

            Assert.That(r.ExcedioTiempo, Is.False);
            Assert.That(r.ExitCode, Is.EqualTo(0));
            Assert.That(r.Salida, Does.Contain("hola"));
        }

        [Test]
        public void Ejecutor_ProcesoColgado_SeTerminaConSusHijos_YConservaLaSalidaParcial()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var cronometro = Stopwatch.StartNew();
                var r = EjecutorDeProcesos.Ejecutar(Info(CrearProgramaLento(temp.Ruta, "lento.cmd")), null, TimeSpan.FromSeconds(1));
                cronometro.Stop();

                Assert.That(r.ExcedioTiempo, Is.True);
                Assert.That(cronometro.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
                Assert.That(r.Salida, Does.Contain("iniciando"));
            }
        }

        [Test]
        public void Ejecutor_SinTiempoMaximo_EsperaHastaQueTermine()
        {
            var r = EjecutorDeProcesos.Ejecutar(
                new ProcessStartInfo("cmd.exe", "/c ping -n 2 127.0.0.1 >nul") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true },
                null, null);

            Assert.That(r.ExcedioTiempo, Is.False);
            Assert.That(r.ExitCode, Is.EqualTo(0));
        }

        [Test]
        public void GitClient_SiGitSeCuelga_FallaConMensajeDeTiempoExcedido()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                var git = new GitClient(CrearProgramaLento(temp.Ruta, "git.cmd"), Path.Combine(temp.Ruta, "tmp"), TimeSpan.FromSeconds(1));

                var r = git.ClonarORama("https://ejemplo/repo.git", "master", Path.Combine(temp.Ruta, "clon"), "usuario", "clave");

                Assert.That(r.IsFailure, Is.True);
                Assert.That(r.Error, Does.Contain("git clone").And.Contain("superó el tiempo máximo"));
            }
        }

        [Test]
        public void MsBuildRunner_SiMsBuildSeCuelga_FallaConMensajeDeTiempoExcedido()
        {
            using (var temp = new CarpetaTemporalDePrueba())
            {
                Directory.CreateDirectory(Path.Combine(temp.Ruta, "Proyecto"));
                var runner = new MsBuildRunner(CrearProgramaLento(temp.Ruta, "msbuild.cmd"), TimeSpan.FromSeconds(1));

                var r = runner.EjecutarPaso(new PasoDeBuild(1, "Proyecto"), temp.Ruta);

                Assert.That(r.IsFailure, Is.True);
                Assert.That(r.Error, Does.Contain("MSBuild superó el tiempo máximo").And.Contain("Proyecto"));
            }
        }
    }
}
