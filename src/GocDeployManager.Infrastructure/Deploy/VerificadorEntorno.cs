using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;

namespace GocDeployManager.Infrastructure.Deploy
{
    public sealed class VerificadorEntorno : IVerificadorEntorno
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(string directorio, out ulong libresParaElUsuario, out ulong total, out ulong libresTotal);

        private readonly string _rutaGitExe;
        private readonly string _rutaMsBuildExe;

        public VerificadorEntorno(string rutaGitExe, string rutaMsBuildExe)
        {
            _rutaGitExe = Guard.ContraNuloOVacio(rutaGitExe, nameof(rutaGitExe));
            _rutaMsBuildExe = Guard.ContraNuloOVacio(rutaMsBuildExe, nameof(rutaMsBuildExe));
        }

        public Result VerificarGit()
        {
            try
            {
                var info = new ProcessStartInfo(_rutaGitExe, "--version")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                };
                var r = EjecutorDeProcesos.Ejecutar(info, null, TimeSpan.FromSeconds(15));
                if (r.ExcedioTiempo)
                    return Result.Fail($"git no respondió ('{_rutaGitExe} --version' tardó más de 15 s).");
                return r.ExitCode == 0
                    ? Result.Ok()
                    : Result.Fail($"git devolvió el código {r.ExitCode} al ejecutar '{_rutaGitExe} --version'.");
            }
            catch (Exception ex)
            {
                return Result.Fail($"No se encontró git ('{_rutaGitExe}'): {ex.Message} Instale Git o ajuste 'RutaGitExe' en appsettings.local.json.", ex);
            }
        }

        public Result VerificarMsBuild() =>
            ExisteEjecutable(_rutaMsBuildExe)
                ? Result.Ok()
                : Result.Fail($"No se encontró MSBuild en '{_rutaMsBuildExe}'. Ajuste 'RutaMsBuildExe' en appsettings.local.json.");

        public Result VerificarCarpetaEscribible(string ruta)
        {
            Guard.ContraNuloOVacio(ruta, nameof(ruta));

            var archivoEnElCamino = ArchivoEnElCamino(ruta);
            if (archivoEnElCamino != null)
                return Result.Fail($"'{archivoEnElCamino}' es un archivo, no una carpeta: no se puede usar como parte del destino '{ruta}'.");

            var existente = CarpetaExistenteMasCercana(ruta);
            if (existente == null)
                return Result.Fail($"La ruta '{ruta}' no es accesible (ninguna de sus carpetas existe o no hay conexión con el recurso).");

            var sonda = Path.Combine(existente, ".goc-prueba-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(sonda, "prueba de escritura de GocDeployManager");
                File.Delete(sonda);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail($"No se puede escribir en '{existente}' (destino '{ruta}'): {ex.Message}", ex);
            }
        }

        public long? ObtenerEspacioLibre(string ruta)
        {
            var existente = string.IsNullOrWhiteSpace(ruta) ? null : CarpetaExistenteMasCercana(ruta);
            if (existente == null)
                return null;

            // Funciona con unidades y con recursos compartidos \\servidor\recurso (DriveInfo no).
            var directorio = existente.EndsWith(Path.DirectorySeparatorChar.ToString()) ? existente : existente + Path.DirectorySeparatorChar;
            return GetDiskFreeSpaceEx(directorio, out var libres, out _, out _)
                ? (long)Math.Min(libres, long.MaxValue)
                : (long?)null;
        }

        // Un archivo donde debería haber una carpeta (el propio destino o un tramo de su ruta) haría fallar la copia al final.
        private static string ArchivoEnElCamino(string ruta)
        {
            try
            {
                var actual = Path.GetFullPath(ruta.Trim().Trim('"'));
                while (!string.IsNullOrEmpty(actual) && !Directory.Exists(actual))
                {
                    if (File.Exists(actual))
                        return actual;
                    actual = Path.GetDirectoryName(actual);
                }
            }
            catch (Exception)
            {
                // formato inválido: lo informa la comprobación de accesibilidad
            }

            return null;
        }

        private static string CarpetaExistenteMasCercana(string ruta)
        {
            try
            {
                var actual = Path.GetFullPath(ruta.Trim().Trim('"'));
                while (!string.IsNullOrEmpty(actual))
                {
                    if (Directory.Exists(actual))
                        return actual;
                    actual = Path.GetDirectoryName(actual);
                }
            }
            catch (Exception)
            {
                // ruta con formato inválido: se trata como no accesible
            }

            return null;
        }

        private static bool ExisteEjecutable(string ruta)
        {
            if (Path.IsPathRooted(ruta))
                return File.Exists(ruta);

            var rutas = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);
            return File.Exists(ruta) || rutas.Where(p => !string.IsNullOrWhiteSpace(p)).Any(p => File.Exists(Path.Combine(p.Trim(), ruta)));
        }
    }
}
