using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace GocDeployManager.EndToEnd.Tests
{
    /// <summary>
    /// Un "Bitbucket" local: repositorio git real en una carpeta, con un proyecto MSBuild real que compila copiando
    /// la carpeta <c>Web</c> a <c>Salida</c> (mismos objetivos Clean/Build que invoca la aplicación).
    /// El repositorio se clona por ruta de archivo, así que no necesita red ni credenciales.
    /// </summary>
    internal sealed class RepositorioGitDePrueba
    {
        public const string CarpetaProyecto = "Proyecto";
        public const string CarpetaPrecompilada = "Salida";

        private const string ProyectoValido = @"<Project DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><Salida>$(MSBuildProjectDirectory)\..\Salida</Salida></PropertyGroup>
  <Target Name=""Clean""><RemoveDir Directories=""$(Salida)"" /></Target>
  <Target Name=""Build"">
    <ItemGroup><Fuente Include=""$(MSBuildProjectDirectory)\..\Web\**\*"" /></ItemGroup>
    <Copy SourceFiles=""@(Fuente)"" DestinationFiles=""@(Fuente->'$(Salida)\%(RecursiveDir)%(Filename)%(Extension)')"" />
  </Target>
</Project>";

        private const string ProyectoQueFalla = @"<Project DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <Target Name=""Clean"" />
  <Target Name=""Build""><Error Text=""error de compilación simulado"" /></Target>
</Project>";

        public string Ruta { get; }
        public string Rama { get; }

        public RepositorioGitDePrueba(string ruta, string rama)
        {
            Ruta = ruta;
            Rama = rama;
            Directory.CreateDirectory(ruta);
            Git("init", "-q");
            Git("checkout", "-q", "-b", rama);
        }

        public static bool GitDisponible()
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo("git", "--version") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }))
                {
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Escribe (o reemplaza) un archivo de la carpeta <c>Web</c>, la que se "compila" y despliega.</summary>
        public void EscribirWeb(string relativa, string contenido) => Escribir(Path.Combine("Web", relativa), contenido);

        public void BorrarWeb(string relativa) => File.Delete(Path.Combine(Ruta, "Web", relativa));

        public void EscribirProyecto(bool queCompile) => Escribir(Path.Combine(CarpetaProyecto, "build.proj"), queCompile ? ProyectoValido : ProyectoQueFalla);

        public void Commit(string mensaje)
        {
            Git("add", "-A");
            Git("-c", "user.name=Prueba", "-c", "user.email=prueba@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", mensaje);
        }

        private void Escribir(string relativa, string contenido)
        {
            var ruta = Path.Combine(Ruta, relativa);
            Directory.CreateDirectory(Path.GetDirectoryName(ruta));
            File.WriteAllText(ruta, contenido);
        }

        private void Git(params string[] argumentos)
        {
            var info = new ProcessStartInfo("git") { WorkingDirectory = Ruta, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var a in argumentos) info.ArgumentList.Add(a);

            using (var p = Process.Start(info))
            {
                var salida = new StringBuilder();
                p.OutputDataReceived += (s, e) => salida.AppendLine(e.Data);
                p.ErrorDataReceived += (s, e) => salida.AppendLine(e.Data);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new InvalidOperationException($"git {string.Join(" ", argumentos)} falló ({p.ExitCode}): {salida}");
            }
        }
    }
}
