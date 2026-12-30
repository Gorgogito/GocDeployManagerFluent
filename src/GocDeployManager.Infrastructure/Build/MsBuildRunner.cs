using System;
using System.Diagnostics;
using System.IO;
using GocDeployManager.Infrastructure.Deploy;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Infrastructure.Build
{
    /// <summary>
    /// Ejecuta "cd carpetaProyecto &amp;&amp; msbuild /t:Clean,Build [parámetros]"
    /// exactamente como hacen hoy compilacion.bat de SIT/IDI/ProPag.
    /// </summary>
    public sealed class MsBuildRunner : IMsBuildRunner
    {
        private readonly string _rutaMsBuildExe;
        private readonly TimeSpan? _tiempoMaximo;

        public MsBuildRunner(string rutaMsBuildExe, TimeSpan? tiempoMaximo = null)
        {
            _rutaMsBuildExe = Guard.ContraNuloOVacio(rutaMsBuildExe, nameof(rutaMsBuildExe));
            _tiempoMaximo = tiempoMaximo;
        }

        public Result<string> EjecutarPaso(PasoDeBuild paso, string rutaBase, Action<string> onLineaSalida = null)
        {
            Guard.ContraNulo(paso, nameof(paso));
            Guard.ContraNuloOVacio(rutaBase, nameof(rutaBase));

            var carpetaProyecto = Path.Combine(rutaBase, paso.CarpetaProyecto);
            if (!Directory.Exists(carpetaProyecto))
                return Result.Fail<string>($"No se encontró la carpeta del proyecto '{paso.CarpetaProyecto}' en '{rutaBase}'.");

            var argumentos = "/t:Clean,Build";
            if (!string.IsNullOrEmpty(paso.ParametrosMsBuild))
                argumentos += " " + paso.ParametrosMsBuild;

            try
            {
                var infoProceso = new ProcessStartInfo
                {
                    FileName = _rutaMsBuildExe,
                    Arguments = argumentos,
                    WorkingDirectory = carpetaProyecto,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                var ejecucion = EjecutorDeProcesos.Ejecutar(infoProceso, onLineaSalida, _tiempoMaximo);

                if (ejecucion.ExcedioTiempo)
                    return Result.Fail<string>($"MSBuild superó el tiempo máximo de {EjecutorDeProcesos.Describir(_tiempoMaximo.Value)} en '{paso.CarpetaProyecto}' y se canceló.{Environment.NewLine}{ejecucion.Salida}");

                return ejecucion.ExitCode == 0
                    ? Result.Ok(ejecucion.Salida)
                    : Result.Fail<string>($"MSBuild terminó con código {ejecucion.ExitCode} en '{paso.CarpetaProyecto}'.{Environment.NewLine}{ejecucion.Salida}");
            }
            catch (Exception ex)
            {
                return Result.Fail<string>($"No se pudo ejecutar MSBuild para '{paso.CarpetaProyecto}': {ex.Message}", ex);
            }
        }
    }
}
