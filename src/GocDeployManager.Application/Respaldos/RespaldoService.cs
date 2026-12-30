using System;
using System.Collections.Generic;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Respaldos
{
    /// <summary>
    /// Consulta y restaura los respaldos tomados antes de cada despliegue. Restaurar deja la carpeta
    /// del ambiente tal como estaba antes del despliegue que originó el respaldo, y queda en el historial.
    /// </summary>
    public sealed class RespaldoService
    {
        /// <summary>Valor de la columna GOC del historial para una reversión.</summary>
        public const string EtiquetaReversion = Despliegue.EtiquetaReversion;

        private readonly IRespaldoStore _respaldos;
        private readonly RestauradorDeRespaldos _restaurador;
        private readonly IExclusionRulesRepository _exclusionRules;
        private readonly IDeployHistoryRepository _historial;
        private readonly IBloqueoDespliegue _bloqueo;
        private readonly IAppLogger _logger;
        private readonly INotificadorDespliegue _notificador;

        public RespaldoService(
            IRespaldoStore respaldos,
            IFileDeployer deployer,
            IExclusionRulesRepository exclusionRules,
            IDeployHistoryRepository historial,
            IBloqueoDespliegue bloqueo,
            IAppLogger logger,
            string carpetaTemporal,
            INotificadorDespliegue notificador = null)
        {
            _respaldos = Guard.ContraNulo(respaldos, nameof(respaldos));
            _restaurador = new RestauradorDeRespaldos(respaldos, deployer, carpetaTemporal);
            _exclusionRules = Guard.ContraNulo(exclusionRules, nameof(exclusionRules));
            _historial = Guard.ContraNulo(historial, nameof(historial));
            _bloqueo = Guard.ContraNulo(bloqueo, nameof(bloqueo));
            _logger = Guard.ContraNulo(logger, nameof(logger));
            _notificador = notificador;
        }

        public IReadOnlyList<Respaldo> Listar(string ambiente = null, string sistemaCodigo = null) =>
            _respaldos.Listar(ambiente, sistemaCodigo);

        /// <summary>
        /// Restaura <paramref name="respaldo"/> en su carpeta de origen. Antes toma un respaldo del estado actual,
        /// de modo que la reversión también se puede deshacer. Registra el resultado en el historial.
        /// </summary>
        public Result Restaurar(Respaldo respaldo, string usuarioAplicacion, string usuarioWindows, string equipo, Action<string> progreso = null)
        {
            Guard.ContraNulo(respaldo, nameof(respaldo));
            Guard.ContraNuloOVacio(usuarioAplicacion, nameof(usuarioAplicacion));

            // Revertir mientras otro operador despliega en el mismo ambiente sería pisarse los archivos.
            using (var bloqueo = _bloqueo.Adquirir(respaldo.Ambiente, usuarioAplicacion, equipo))
            {
                if (bloqueo.Estado == EstadoBloqueo.Ocupado)
                {
                    _logger.Warn($"Reversión rechazada, ambiente ocupado: {bloqueo.Mensaje}");
                    return Result.Fail(bloqueo.Mensaje);
                }

                if (bloqueo.Estado == EstadoBloqueo.NoDisponible)
                {
                    _logger.Warn($"Bloqueo de ambiente no disponible: {bloqueo.Mensaje}");
                    progreso?.Invoke("ADVERTENCIA: " + bloqueo.Mensaje);
                }

                return RestaurarConAmbienteReservado(respaldo, usuarioAplicacion, usuarioWindows, equipo, progreso);
            }
        }

        private Result RestaurarConAmbienteReservado(Respaldo respaldo, string usuarioAplicacion, string usuarioWindows, string equipo, Action<string> progreso)
        {
            var inicio = DateTime.Now;
            var observaciones = $"Restauración del respaldo {respaldo.Id} (anterior al despliegue de {Texto(respaldo.Referencia, "origen desconocido")}) en {respaldo.RutaDestino}.";
            _logger.Info($"Reversión iniciada: respaldo={respaldo.Id} ambiente={respaldo.Ambiente} sistema={respaldo.SistemaCodigo} usuario={usuarioAplicacion}");

            var notas = new List<string>();
            var resultado = Ejecutar(respaldo, usuarioAplicacion, progreso, notas);
            if (notas.Count > 0)
                observaciones += " " + string.Join(" ", notas);
            var duracion = DateTime.Now - inicio;

            var registro = resultado.IsSuccess
                ? Despliegue.RegistrarExitoso(usuarioAplicacion, usuarioWindows, equipo, EtiquetaReversion, $"Respaldo {respaldo.Id}",
                    respaldo.Ambiente, new[] { respaldo.SistemaCodigo }, TimeSpan.Zero, duracion, observaciones)
                : Despliegue.RegistrarFallido(usuarioAplicacion, usuarioWindows, equipo, EtiquetaReversion, $"Respaldo {respaldo.Id}",
                    respaldo.Ambiente, new[] { respaldo.SistemaCodigo }, TimeSpan.Zero, duracion, resultado.Error, observaciones);

            _historial.Registrar(registro);
            try { _notificador?.Notificar(registro); }
            catch (Exception ex) { _logger.Error("Error inesperado al enviar el aviso de la reversión.", ex); }
            if (resultado.IsSuccess) _logger.Info($"Reversión exitosa: respaldo={respaldo.Id}.");
            else _logger.Error($"Reversión fallida: respaldo={respaldo.Id}. Motivo: {resultado.Error}");

            return resultado;
        }

        private Result Ejecutar(Respaldo respaldo, string usuarioAplicacion, Action<string> progreso, List<string> notas)
        {
            // Sin las reglas de exclusión no se restaura: se pisaría el web.config actual del ambiente.
            IReadOnlyList<string> patrones;
            try { patrones = _exclusionRules.ObtenerPatrones(); }
            catch (Exception ex) { return Result.Fail($"No se pudieron leer las reglas de exclusión: {ex.Message}"); }

            // El estado actual se respalda una vez leído el respaldo y antes de reemplazar nada: la reversión también se puede deshacer.
            var resultado = _restaurador.Restaurar(respaldo, patrones, progreso, antesDeReemplazar: () =>
            {
                progreso?.Invoke("Respaldando el estado actual antes de revertir...");
                var previo = _respaldos.Crear(respaldo.Ambiente, respaldo.SistemaCodigo, respaldo.RutaDestino, EtiquetaReversion, usuarioAplicacion);
                if (previo.IsFailure)
                    return Result.Fail($"{previo.Error} No se revirtió nada.");
                if (previo.Value != null)
                    notas.Add($"Estado previo a la reversión respaldado como {previo.Value.Id}.");
                return Result.Ok();
            });

            if (resultado.IsSuccess)
                progreso?.Invoke("Restauración finalizada.");
            return resultado;
        }

        private static string Texto(string valor, string respaldo) => string.IsNullOrWhiteSpace(valor) ? respaldo : valor;
    }
}
