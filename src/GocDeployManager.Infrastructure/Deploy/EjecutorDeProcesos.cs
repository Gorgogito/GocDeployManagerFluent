using System;
using System.Diagnostics;
using System.Text;

namespace GocDeployManager.Infrastructure.Deploy
{
    /// <summary>Resultado de ejecutar un proceso externo.</summary>
    public sealed class EjecucionDeProceso
    {
        public int ExitCode { get; }
        public string Salida { get; }

        /// <summary>El proceso superó el tiempo máximo y se terminó (junto con sus procesos hijos).</summary>
        public bool ExcedioTiempo { get; }

        public EjecucionDeProceso(int exitCode, string salida, bool excedioTiempo)
        {
            ExitCode = exitCode;
            Salida = salida;
            ExcedioTiempo = excedioTiempo;
        }
    }

    /// <summary>
    /// Ejecuta git.exe / MSBuild.exe con la salida en vivo y un tiempo máximo opcional. Sin él, un proceso
    /// colgado dejaba la aplicación esperando para siempre.
    /// </summary>
    public static class EjecutorDeProcesos
    {
        /// <param name="tiempoMaximo">Null o cero: sin límite.</param>
        public static EjecucionDeProceso Ejecutar(ProcessStartInfo info, Action<string> onLineaSalida, TimeSpan? tiempoMaximo)
        {
            using (var proceso = new Process { StartInfo = info })
            {
                var salida = new StringBuilder();
                DataReceivedEventHandler alRecibirLinea = (s, e) =>
                {
                    if (e.Data == null)
                        return;

                    lock (salida)
                        salida.AppendLine(e.Data);
                    onLineaSalida?.Invoke(e.Data);
                };
                proceso.OutputDataReceived += alRecibirLinea;
                proceso.ErrorDataReceived += alRecibirLinea;

                proceso.Start();
                proceso.BeginOutputReadLine();
                proceso.BeginErrorReadLine();

                var excedio = false;
                if (tiempoMaximo.HasValue && tiempoMaximo.Value > TimeSpan.Zero)
                {
                    if (!proceso.WaitForExit((int)Math.Min(tiempoMaximo.Value.TotalMilliseconds, int.MaxValue)))
                    {
                        excedio = true;
                        try { proceso.Kill(entireProcessTree: true); }
                        catch (InvalidOperationException) { /* terminó justo ahora */ }
                    }
                }

                // Sin argumento espera también a que se vacíen los flujos de salida asíncronos.
                proceso.WaitForExit();

                string texto;
                lock (salida)
                    texto = salida.ToString();

                return new EjecucionDeProceso(excedio ? -1 : proceso.ExitCode, texto, excedio);
            }
        }

        public static string Describir(TimeSpan tiempo) =>
            tiempo.TotalMinutes >= 1 ? $"{tiempo.TotalMinutes:0.#} min" : $"{tiempo.TotalSeconds:0.#} s";
    }
}
