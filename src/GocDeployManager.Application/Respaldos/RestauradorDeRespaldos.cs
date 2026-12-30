using System;
using System.Collections.Generic;
using System.IO;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Respaldos
{
    /// <summary>
    /// Restaura el contenido de un respaldo en la carpeta de la que salió: lo descomprime aparte y lo copia con las mismas
    /// reglas que un despliegue (respetando los archivos protegidos). No toma el bloqueo del ambiente ni registra en el
    /// historial: eso lo decide quien lo usa (la reversión manual y la reversión automática tras un despliegue fallido).
    /// </summary>
    public sealed class RestauradorDeRespaldos
    {
        private readonly IRespaldoStore _respaldos;
        private readonly IFileDeployer _deployer;
        private readonly string _carpetaTemporal;

        public RestauradorDeRespaldos(IRespaldoStore respaldos, IFileDeployer deployer, string carpetaTemporal)
        {
            _respaldos = Guard.ContraNulo(respaldos, nameof(respaldos));
            _deployer = Guard.ContraNulo(deployer, nameof(deployer));
            _carpetaTemporal = Guard.ContraNuloOVacio(carpetaTemporal, nameof(carpetaTemporal));
        }

        /// <param name="antesDeReemplazar">
        /// Se ejecuta cuando el respaldo ya se leyó con éxito y justo antes de reemplazar el contenido (p. ej. para respaldar
        /// el estado actual). Si falla, no se restaura nada.
        /// </param>
        public Result Restaurar(Respaldo respaldo, IReadOnlyList<string> patronesExclusion, Action<string> progreso = null, Func<Result> antesDeReemplazar = null)
        {
            Guard.ContraNulo(respaldo, nameof(respaldo));

            var extraccion = Path.Combine(_carpetaTemporal, "Reversion-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Se comprueba que el respaldo se puede leer ANTES de tocar el ambiente.
                progreso?.Invoke("Leyendo el respaldo...");
                var extraido = _respaldos.ExtraerA(respaldo, extraccion);
                if (extraido.IsFailure)
                    return extraido;

                if (antesDeReemplazar != null)
                {
                    var previo = antesDeReemplazar();
                    if (previo.IsFailure)
                        return previo;
                }

                progreso?.Invoke($"Restaurando {respaldo.Archivos} archivo(s) en '{respaldo.RutaDestino}'...");
                var copia = _deployer.Copiar(extraccion, respaldo.RutaDestino, patronesExclusion);
                return copia.IsFailure ? Result.Fail($"Falló la restauración: {copia.Error}") : Result.Ok();
            }
            finally
            {
                try { if (Directory.Exists(extraccion)) Directory.Delete(extraccion, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
