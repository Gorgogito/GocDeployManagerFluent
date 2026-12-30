using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GocDeployManager.Common;
using GocDeployManager.Application.Respaldos;
using GocDeployManager.Domain.Abstractions;
using Entidades = GocDeployManager.Domain.Entities;

namespace GocDeployManager.Application.Deploy
{
    /// <summary>
    /// El caso de uso central: clonar, compilar y copiar cada sistema del GOC,
    /// registrando el resultado en el historial — exitoso o fallido, siempre
    /// (sección 11 del análisis). No admite cancelación una vez iniciado
    /// (decisión del cliente).
    /// </summary>
    public sealed class DeploymentOrchestrator
    {
        private static readonly Regex PatronLineaDeError = new Regex(@"\berror\b", RegexOptions.IgnoreCase);

        private readonly IGitClient _git;
        private readonly IMsBuildRunner _msbuild;
        private readonly IFileDeployer _deployer;
        private readonly ISistemaRepository _sistemas;
        private readonly IExclusionRulesRepository _exclusionRules;
        private readonly IDeployHistoryRepository _historial;
        private readonly IRespaldoStore _respaldos;
        private readonly IBloqueoDespliegue _bloqueo;
        private readonly IVerificadorEntorno _verificador;
        private readonly long _espacioMinimoBytes;
        private readonly int _respaldosAConservar;
        private readonly bool _revertirSiFalla;
        private readonly INotificadorDespliegue _notificador;
        private readonly RestauradorDeRespaldos _restaurador;
        private readonly IAppLogger _logger;

        public DeploymentOrchestrator(
            IGitClient git,
            IMsBuildRunner msbuild,
            IFileDeployer deployer,
            ISistemaRepository sistemas,
            IExclusionRulesRepository exclusionRules,
            IDeployHistoryRepository historial,
            IRespaldoStore respaldos,
            IBloqueoDespliegue bloqueo,
            IVerificadorEntorno verificador,
            IAppLogger logger,
            int respaldosAConservar = 5,
            long espacioMinimoBytes = 500L * 1024 * 1024,
            bool revertirSiFalla = true,
            string carpetaTemporal = null,
            INotificadorDespliegue notificador = null)
        {
            _git = Guard.ContraNulo(git, nameof(git));
            _msbuild = Guard.ContraNulo(msbuild, nameof(msbuild));
            _deployer = Guard.ContraNulo(deployer, nameof(deployer));
            _sistemas = Guard.ContraNulo(sistemas, nameof(sistemas));
            _exclusionRules = Guard.ContraNulo(exclusionRules, nameof(exclusionRules));
            _historial = Guard.ContraNulo(historial, nameof(historial));
            _respaldos = Guard.ContraNulo(respaldos, nameof(respaldos));
            _bloqueo = Guard.ContraNulo(bloqueo, nameof(bloqueo));
            _verificador = Guard.ContraNulo(verificador, nameof(verificador));
            _logger = Guard.ContraNulo(logger, nameof(logger));
            _respaldosAConservar = Math.Max(1, respaldosAConservar);
            _espacioMinimoBytes = Math.Max(0, espacioMinimoBytes);
            _revertirSiFalla = revertirSiFalla;
            _notificador = notificador;
            _restaurador = new RestauradorDeRespaldos(_respaldos, _deployer,
                string.IsNullOrWhiteSpace(carpetaTemporal) ? Path.Combine(Path.GetTempPath(), "GocDeployManager") : carpetaTemporal);
        }

        public Result EjecutarDespliegue(SolicitudDespliegue solicitud, IProgress<Entidades.MensajeSalidaDespliegue> progreso = null)
        {
            Guard.ContraNulo(solicitud, nameof(solicitud));

            // Un solo operador por ambiente a la vez. Si está ocupado no se hace nada (ni se registra en el historial:
            // no hubo despliegue); si no se puede verificar, se avisa y se continúa para no dejar a todos sin poder desplegar.
            using (var bloqueo = _bloqueo.Adquirir(solicitud.Ambiente.Nombre, solicitud.UsuarioAplicacion, solicitud.Equipo))
            {
                if (bloqueo.Estado == EstadoBloqueo.Ocupado)
                {
                    _logger.Warn($"Despliegue rechazado, ambiente ocupado: {bloqueo.Mensaje}");
                    ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Finalizacion, "FINALIZACIÓN");
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, bloqueo.Mensaje, esResumen: true);
                    return Result.Fail(bloqueo.Mensaje);
                }

                if (bloqueo.Estado == EstadoBloqueo.NoDisponible)
                {
                    _logger.Warn($"Bloqueo de ambiente no disponible: {bloqueo.Mensaje}");
                    Reportar(progreso, Entidades.NivelMensajeSalida.Warning, "ADVERTENCIA: " + bloqueo.Mensaje + " Se continúa sin exclusión entre operadores.");
                }

                return EjecutarConAmbienteReservado(solicitud, progreso);
            }
        }

        private Result EjecutarConAmbienteReservado(SolicitudDespliegue solicitud, IProgress<Entidades.MensajeSalidaDespliegue> progreso)
        {
            var cronometroTotal = Stopwatch.StartNew();
            var cronometroCompilacion = new Stopwatch();
            var cronometroDespliegue = new Stopwatch();

            _logger.Info($"Despliegue iniciado: referencia={solicitud.Referencia.Etiqueta} rama={solicitud.Referencia.Rama} ambiente={solicitud.Ambiente.Nombre} sistemas={string.Join(",", solicitud.Sistemas.Select(s => s.Codigo))} usuario={solicitud.UsuarioAplicacion}");

            // "SISTEMA = id": queda en las observaciones del historial para saber qué respaldo revierte este despliegue.
            var respaldosCreados = new List<string>();

            if (solicitud.EsCarpetaLocal)
            {
                // Se revisan todas las carpetas antes de empezar: una carpeta equivocada en el
                // segundo sistema no debe dejar el ambiente a medio desplegar.
                var error = ValidarCarpetasLocales(solicitud);
                if (error != null)
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, TimeSpan.Zero, TimeSpan.Zero, progreso, "Validación", error);
                }
            }

            // Las reglas de exclusión protegen archivos como el web.config del ambiente: si no se pueden leer, no se
            // arranca (desplegar sin ellas sobrescribiría esos archivos).
            IReadOnlyList<string> patronesExclusion;
            try
            {
                patronesExclusion = _exclusionRules.ObtenerPatrones();
            }
            catch (Exception ex)
            {
                var error = $"No se pudieron leer las reglas de exclusión: {ex.Message}";
                Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                return RegistrarFalloYDevolver(respaldosCreados, solicitud, TimeSpan.Zero, TimeSpan.Zero, progreso, "Verificación previa", error);
            }

            // Verificación previa: herramientas, carpetas de destino y espacio. Si algo falla no se clona ni compila nada.
            var problemas = VerificarEntorno(solicitud, progreso);
            if (problemas.Count > 0)
            {
                var error = "Verificación previa: " + string.Join(" | ", problemas);
                return RegistrarFalloYDevolver(respaldosCreados, solicitud, TimeSpan.Zero, TimeSpan.Zero, progreso, "Verificación previa", error);
            }

            // ── Fase 1: preparar TODOS los sistemas (validar, clonar, compilar) sin tocar ningún ambiente. ──
            // Un fallo de compilación en el último sistema no debe dejar desplegados a los anteriores.
            var preparados = new List<SistemaPreparado>();
            foreach (var sistema in solicitud.Sistemas)
            {
                ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Validacion, $"VALIDACIÓN — {sistema.Nombre}");
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Validando);
                Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Resolviendo configuración...", esResumen: true);

                var configuracionResultado = _sistemas.ObtenerConfiguracion(sistema);
                if (configuracionResultado.IsFailure)
                {
                    var error = $"[{sistema.Nombre}] {configuracionResultado.Error}";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Validación", error);
                }

                var ambienteSistema = solicitud.Ambiente.BuscarSistema(sistema);
                if (ambienteSistema == null)
                {
                    var error = $"El ambiente '{solicitud.Ambiente.Nombre}' no tiene configurada una ruta para {sistema.Nombre}.";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Validación", error);
                }

                var configuracion = configuracionResultado.Value;
                string rutaTrabajo;
                string rutaPrecompilada;
                try
                {
                    rutaTrabajo = solicitud.EsCarpetaLocal
                        ? solicitud.CarpetasLocales[sistema.Codigo]
                        : CombinarRutaValidada(solicitud.RutaClonadoBase, sistema.Codigo, solicitud.Referencia.CarpetaTrabajo);
                }
                catch (ArgumentException ex)
                {
                    var error = $"[{sistema.Nombre}] El código de sistema configurado tiene caracteres inválidos para una ruta (revisá Configuración › Bitbucket): {ex.Message}";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Validación", error);
                }

                try
                {
                    rutaPrecompilada = CombinarRutaValidada(rutaTrabajo, configuracion.CarpetaPrecompilada);
                }
                catch (ArgumentException ex)
                {
                    var error = $"[{sistema.Nombre}] La carpeta precompilada configurada tiene caracteres inválidos para una ruta (revisá Configuración › Bitbucket): {ex.Message}";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Validación", error);
                }

                Reportar(progreso, Entidades.NivelMensajeSalida.Success, $"[{sistema.Nombre}] Configuración válida.");

                if (solicitud.EsCarpetaLocal)
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Warning,
                        $"[{sistema.Nombre}] Usando la carpeta local '{rutaTrabajo}' (sin git).");
                }
                else
                {
                    ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Clonado, $"CLONADO — {sistema.Nombre}");
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Clonando);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Rama: {solicitud.Referencia.Rama}");
                    Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Clonando/actualizando repositorio...", esResumen: true);

                    var clonado = _git.ClonarORama(
                        configuracion.RepositorioUrl, solicitud.Referencia.Rama, rutaTrabajo,
                        solicitud.UsuarioBitbucket, solicitud.ContrasenaBitbucket,
                        linea => ReportarSalidaDeProceso(progreso, linea));

                    if (clonado.IsFailure)
                    {
                        var error = $"[{sistema.Nombre}] Clonado: {PrimeraLinea(clonado.Error)}";
                        ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                        Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                        return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                            progreso, "Clonado", $"[{sistema.Nombre}] Clonado: {clonado.Error}");
                    }

                    Reportar(progreso, Entidades.NivelMensajeSalida.Success, $"[{sistema.Nombre}] Clonado finalizado correctamente.");
                }

                ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Compilacion, $"COMPILACIÓN — {sistema.Nombre}");
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Compilando);
                cronometroCompilacion.Start();
                foreach (var paso in configuracion.SecuenciaDeBuild.Pasos)
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Compilando {paso.CarpetaProyecto}...", esResumen: true);
                    var build = _msbuild.EjecutarPaso(paso, rutaTrabajo, linea => ReportarSalidaDeProceso(progreso, linea));

                    if (build.IsFailure)
                    {
                        cronometroCompilacion.Stop();
                        var error = $"[{sistema.Nombre}] Build ({paso.CarpetaProyecto}): {PrimeraLinea(build.Error)}";
                        ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                        Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                        return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                            progreso, "Compilación", $"[{sistema.Nombre}] Build ({paso.CarpetaProyecto}): {build.Error}");
                    }

                    Reportar(progreso, Entidades.NivelMensajeSalida.Success, $"[{sistema.Nombre}] {paso.CarpetaProyecto}: OK");
                }
                cronometroCompilacion.Stop();

                preparados.Add(new SistemaPreparado(sistema, ambienteSistema.RutaDestino, rutaPrecompilada));
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Preparado);
            }

            // ── Fase 2: respaldar el estado actual de TODOS los destinos antes de copiar nada. ──
            // Si no se puede respaldar alguno, no se despliega ninguno: sin respaldo no habría forma de volver atrás.
            var respaldosPorSistema = new Dictionary<string, Entidades.Respaldo>();
            foreach (var preparado in preparados)
            {
                var sistema = preparado.Sistema;
                ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Despliegue, $"DESPLIEGUE — {sistema.Nombre}");
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Respaldando);
                Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Preparando archivos...", esResumen: true);
                Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] Respaldando el contenido actual de '{preparado.RutaDestino}'...", esResumen: true);

                var respaldo = _respaldos.Crear(solicitud.Ambiente.Nombre, sistema.Codigo, preparado.RutaDestino,
                    solicitud.Referencia.Etiqueta, solicitud.UsuarioAplicacion);
                if (respaldo.IsFailure)
                {
                    var error = $"[{sistema.Nombre}] Respaldo: {respaldo.Error} No se desplegó nada.";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Respaldo", error);
                }

                if (respaldo.Value == null)
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{sistema.Nombre}] El destino no tiene contenido previo: no hay nada que respaldar.");
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Preparado);
                    continue;
                }

                respaldosPorSistema[sistema.Codigo] = respaldo.Value;
                respaldosCreados.Add($"{sistema.Codigo} = {respaldo.Value.Id}");
                Reportar(progreso, Entidades.NivelMensajeSalida.Success,
                    $"[{sistema.Nombre}] Respaldo {respaldo.Value.Id} creado ({respaldo.Value.Archivos} archivo(s), {Tamano(respaldo.Value.Bytes)}).");
                _respaldos.Depurar(solicitud.Ambiente.Nombre, sistema.Codigo, _respaldosAConservar);
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Preparado);
            }

            // ── Fase 3: copiar. Si una copia falla, lo ya copiado se devuelve a su estado anterior (todo o nada). ──
            var copiados = new List<(SistemaPreparado Sistema, Entidades.Respaldo Respaldo)>();
            foreach (var preparado in preparados)
            {
                var sistema = preparado.Sistema;
                var archivosCopiados = 0;
                var archivosProtegidos = 0;
                var archivosSinCambios = 0;
                Action<string, ResultadoArchivo> onArchivo = (nombre, resultado) =>
                {
                    switch (resultado)
                    {
                        case ResultadoArchivo.Protegido:
                            archivosProtegidos++;
                            Reportar(progreso, Entidades.NivelMensajeSalida.Debug, $"[{sistema.Nombre}] Omitiendo {nombre} (archivo protegido).");
                            break;
                        case ResultadoArchivo.SinCambios:
                            archivosSinCambios++; // no se anota por archivo: en un redespliegue serían cientos de líneas
                            break;
                        default:
                            archivosCopiados++;
                            Reportar(progreso, Entidades.NivelMensajeSalida.Debug, $"[{sistema.Nombre}] Copiando {nombre}");
                            break;
                    }
                };

                // Se anota antes de copiar: si la copia queda a medias, este sistema también debe revertirse.
                respaldosPorSistema.TryGetValue(sistema.Codigo, out var respaldoDelSistema);
                copiados.Add((preparado, respaldoDelSistema));

                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Copiando);
                cronometroDespliegue.Start();
                var copia = _deployer.Copiar(preparado.RutaPrecompilada, preparado.RutaDestino, patronesExclusion, onArchivo);
                cronometroDespliegue.Stop();

                if (copia.IsFailure)
                {
                    var error = $"[{sistema.Nombre}] Copia: {copia.Error}";
                    ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Fallido);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);

                    var reversion = RevertirAutomaticamente(copiados, patronesExclusion, progreso);
                    return RegistrarFalloYDevolver(respaldosCreados, solicitud, cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                        progreso, "Despliegue", error + " | " + reversion);
                }

                Reportar(progreso, Entidades.NivelMensajeSalida.Success,
                    $"[{sistema.Nombre}] Copia finalizada correctamente. {archivosCopiados} archivo(s) copiado(s), {archivosSinCambios} sin cambios, {archivosProtegidos} protegido(s).");
                ReportarEstado(progreso, sistema, Entidades.EstadoSistemaDespliegue.Desplegado);
            }

            ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Finalizacion, "FINALIZACIÓN");
            Reportar(progreso, Entidades.NivelMensajeSalida.Success,
                $"Despliegue finalizado correctamente. Origen: {solicitud.Referencia.Rama} · Ambiente: {solicitud.Ambiente.Nombre} · " +
                $"Sistemas: {string.Join(", ", solicitud.Sistemas.Select(s => s.Codigo))} · Duración: {cronometroTotal.Elapsed:hh\\:mm\\:ss}.",
                esResumen: true);

            var despliegueExitoso = Entidades.Despliegue.RegistrarExitoso(
                solicitud.UsuarioAplicacion, solicitud.UsuarioWindows, solicitud.Equipo,
                solicitud.Referencia.Etiqueta, solicitud.Referencia.Rama, solicitud.Ambiente.Nombre,
                solicitud.Sistemas.Select(s => s.Codigo), cronometroCompilacion.Elapsed, cronometroDespliegue.Elapsed,
                Observaciones(solicitud, respaldosCreados));

            _historial.Registrar(despliegueExitoso);
            Avisar(despliegueExitoso);
            _logger.Info($"Despliegue exitoso: referencia={solicitud.Referencia.Etiqueta} (compilación {cronometroCompilacion.Elapsed:hh\\:mm\\:ss}, despliegue {cronometroDespliegue.Elapsed:hh\\:mm\\:ss}).");
            return Result.Ok();
        }

        /// <summary>Avisa por los canales configurados. Nunca cambia el resultado del despliegue: un fallo aquí solo se registra.</summary>
        private void Avisar(Entidades.Despliegue despliegue)
        {
            if (_notificador == null) return;
            try
            {
                var r = _notificador.Notificar(despliegue);
                if (r.IsFailure) _logger.Warn($"No se pudo enviar el aviso del despliegue: {r.Error}");
            }
            catch (Exception ex)
            {
                _logger.Error("Error inesperado al enviar el aviso del despliegue.", ex);
            }
        }

        private sealed class SistemaPreparado
        {
            public Entidades.Sistema Sistema { get; }
            public string RutaDestino { get; }
            public string RutaPrecompilada { get; }

            public SistemaPreparado(Entidades.Sistema sistema, string rutaDestino, string rutaPrecompilada)
            {
                Sistema = sistema;
                RutaDestino = rutaDestino;
                RutaPrecompilada = rutaPrecompilada;
            }
        }

        /// <summary>
        /// Tras una copia fallida devuelve cada sistema ya tocado (incluido el que falló, que pudo quedar a medias) a su estado
        /// anterior con el respaldo tomado antes de copiar. Devuelve el resumen que se agrega al error del despliegue.
        /// </summary>
        private string RevertirAutomaticamente(
            IReadOnlyList<(SistemaPreparado Sistema, Entidades.Respaldo Respaldo)> copiados,
            IReadOnlyList<string> patronesExclusion,
            IProgress<Entidades.MensajeSalidaDespliegue> progreso)
        {
            var pendientes = string.Join(", ", copiados.Where(c => c.Respaldo != null).Select(c => $"{c.Sistema.Sistema.Codigo} (respaldo {c.Respaldo.Id})"));

            if (!_revertirSiFalla)
            {
                Reportar(progreso, Entidades.NivelMensajeSalida.Warning, "La reversión automática está desactivada: el ambiente puede haber quedado a medias.");
                return "Reversión automática desactivada: restaure " + (pendientes.Length > 0 ? pendientes : "los sistemas afectados") +
                       " desde Historial › Respaldos y reversión.";
            }

            Reportar(progreso, Entidades.NivelMensajeSalida.Warning,
                "REVERSIÓN AUTOMÁTICA: se devuelven a su estado anterior los sistemas que ya se habían copiado.", esResumen: true);

            var revertidos = new List<string>();
            var sinContenidoPrevio = new List<string>();
            var fallidos = new List<string>();

            for (var i = copiados.Count - 1; i >= 0; i--)
            {
                var (preparado, respaldo) = copiados[i];
                var nombre = preparado.Sistema.Nombre;

                if (respaldo == null)
                {
                    sinContenidoPrevio.Add(preparado.Sistema.Codigo);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Warning,
                        $"[{nombre}] No tenía contenido previo: no hay respaldo con qué revertirlo.");
                        ReportarEstado(progreso, preparado.Sistema, Entidades.EstadoSistemaDespliegue.SinRevertir);
                    continue;
                }

                Reportar(progreso, Entidades.NivelMensajeSalida.Info, $"[{nombre}] Restaurando el respaldo {respaldo.Id}...");
                Result resultado;
                try
                {
                    resultado = _restaurador.Restaurar(respaldo, patronesExclusion);
                }
                catch (Exception ex)
                {
                    resultado = Result.Fail(ex.Message);
                }

                if (resultado.IsSuccess)
                {
                    revertidos.Add(preparado.Sistema.Codigo);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Success, $"[{nombre}] Revertido al estado anterior.");
                    ReportarEstado(progreso, preparado.Sistema, Entidades.EstadoSistemaDespliegue.Revertido);
                }
                else
                {
                    fallidos.Add($"{preparado.Sistema.Codigo} (respaldo {respaldo.Id})");
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, $"[{nombre}] No se pudo revertir: {resultado.Error}");
                    ReportarEstado(progreso, preparado.Sistema, Entidades.EstadoSistemaDespliegue.SinRevertir);
                    _logger.Error($"Reversión automática fallida: sistema={preparado.Sistema.Codigo} respaldo={respaldo.Id}. Motivo: {resultado.Error}");
                }
            }

            var partes = new List<string>();
            if (revertidos.Count > 0)
                partes.Add("Se revirtió automáticamente: " + string.Join(", ", revertidos) + ".");
            if (sinContenidoPrevio.Count > 0)
                partes.Add("Sin contenido previo, no se pudo revertir (sus archivos nuevos quedaron en el destino): " + string.Join(", ", sinContenidoPrevio) + ".");
            if (fallidos.Count > 0)
                partes.Add("NO se pudo revertir: " + string.Join(", ", fallidos) + ". Restáurelos a mano desde Historial › Respaldos y reversión.");
            return string.Join(" ", partes);
        }

        private Result RegistrarFalloYDevolver(
            IReadOnlyList<string> respaldosCreados, SolicitudDespliegue solicitud, TimeSpan tiempoCompilacion, TimeSpan tiempoDespliegue,
            IProgress<Entidades.MensajeSalidaDespliegue> progreso, string etapaTexto, string error)
        {
            ReportarInicioEtapa(progreso, Entidades.EtapaProgreso.Finalizacion, "FINALIZACIÓN");
            Reportar(progreso, Entidades.NivelMensajeSalida.Error,
                $"Despliegue finalizado con errores. Rama: {solicitud.Referencia.Rama} · Etapa: {etapaTexto} · Error: {PrimeraLinea(error)}",
                esResumen: true);

            var despliegueFallido = Entidades.Despliegue.RegistrarFallido(
                solicitud.UsuarioAplicacion, solicitud.UsuarioWindows, solicitud.Equipo,
                solicitud.Referencia.Etiqueta, solicitud.Referencia.Rama, solicitud.Ambiente.Nombre,
                solicitud.Sistemas.Select(s => s.Codigo), tiempoCompilacion, tiempoDespliegue, error,
                Observaciones(solicitud, respaldosCreados));

            _historial.Registrar(despliegueFallido);
            Avisar(despliegueFallido);
            _logger.Error($"Despliegue fallido: referencia={solicitud.Referencia.Etiqueta}. Motivo: {error}");
            return Result.Fail(error);
        }

        /// <summary>
        /// Comprueba lo necesario antes de tocar nada y devuelve TODOS los problemas encontrados (no solo el primero),
        /// para que el operador los corrija de una vez.
        /// </summary>
        private List<string> VerificarEntorno(SolicitudDespliegue solicitud, IProgress<Entidades.MensajeSalidaDespliegue> progreso)
        {
            var problemas = new List<string>();
            Reportar(progreso, Entidades.NivelMensajeSalida.Info, "Verificando el entorno (herramientas, carpetas de destino y espacio en disco)...", esResumen: true);

            void Comprobar(Result resultado, string correcto)
            {
                if (resultado.IsFailure)
                {
                    problemas.Add(PrimeraLinea(resultado.Error));
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, resultado.Error);
                }
                else
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Success, correcto);
                }
            }

            void ComprobarEspacio(string descripcion, string ruta)
            {
                if (_espacioMinimoBytes <= 0)
                    return;

                var libre = _verificador.ObtenerEspacioLibre(ruta);
                if (libre == null)
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Warning, $"No se pudo comprobar el espacio libre de {descripcion} ('{ruta}').");
                }
                else if (libre.Value < _espacioMinimoBytes)
                {
                    var error = $"Poco espacio en {descripcion} ('{ruta}'): quedan {Tamano(libre.Value)} y se requieren al menos {Tamano(_espacioMinimoBytes)}.";
                    problemas.Add(error);
                    Reportar(progreso, Entidades.NivelMensajeSalida.Error, error);
                }
                else
                {
                    Reportar(progreso, Entidades.NivelMensajeSalida.Success, $"Espacio libre en {descripcion}: {Tamano(libre.Value)}.");
                }
            }

            if (!solicitud.EsCarpetaLocal)
            {
                Comprobar(_verificador.VerificarGit(), "git disponible.");
                Comprobar(_verificador.VerificarCarpetaEscribible(solicitud.RutaClonadoBase), $"Carpeta de clonado escribible: {solicitud.RutaClonadoBase}");
                ComprobarEspacio("la carpeta de clonado", solicitud.RutaClonadoBase);
            }

            Comprobar(_verificador.VerificarMsBuild(), "MSBuild disponible.");

            foreach (var sistema in solicitud.Sistemas)
            {
                // Si el sistema no tiene ruta en el ambiente, lo informa su propia validación más adelante.
                var destino = solicitud.Ambiente.BuscarSistema(sistema)?.RutaDestino;
                if (string.IsNullOrWhiteSpace(destino))
                    continue;

                Comprobar(_verificador.VerificarCarpetaEscribible(destino), $"[{sistema.Nombre}] Destino accesible y escribible: {destino}");
                ComprobarEspacio($"el destino de {sistema.Nombre}", destino);
            }

            return problemas;
        }

        private string ValidarCarpetasLocales(SolicitudDespliegue solicitud)
        {
            foreach (var sistema in solicitud.Sistemas)
            {
                var carpeta = solicitud.CarpetasLocales[sistema.Codigo];
                if (!Path.IsPathFullyQualified(carpeta) || !Directory.Exists(carpeta))
                    return $"[{sistema.Nombre}] La carpeta local '{carpeta}' no existe. Indica la ruta completa de la carpeta.";

                // Si falta la configuración, lo informa la validación de cada sistema.
                var configuracion = _sistemas.ObtenerConfiguracion(sistema);
                if (configuracion.IsFailure)
                    continue;

                var faltante = configuracion.Value.SecuenciaDeBuild.Pasos
                    .FirstOrDefault(p => !Directory.Exists(Path.Combine(carpeta, p.CarpetaProyecto)));
                if (faltante != null)
                    return $"[{sistema.Nombre}] La carpeta '{carpeta}' no contiene el proyecto '{faltante.CarpetaProyecto}'. Elige la carpeta raíz del repositorio de {sistema.Nombre}.";
            }

            return null;
        }

        // El origen de un despliegue local (no hay rama que lo identifique) y los respaldos tomados quedan en la auditoría.
        private static string Observaciones(SolicitudDespliegue solicitud, IReadOnlyList<string> respaldos)
        {
            var partes = new List<string>();
            if (solicitud.EsCarpetaLocal)
                partes.Add("Desplegado desde carpeta local, sin git: " +
                           string.Join("; ", solicitud.CarpetasLocales.Select(c => $"{c.Key} = {c.Value}")));
            if (respaldos != null && respaldos.Count > 0)
                partes.Add("Respaldos previos: " + string.Join("; ", respaldos));

            return partes.Count == 0 ? null : string.Join(" | ", partes);
        }

        private static string Tamano(long bytes) =>
            bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024.0):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";

        private static void Reportar(IProgress<Entidades.MensajeSalidaDespliegue> progreso, Entidades.NivelMensajeSalida nivel, string texto, bool esResumen = false) =>
            progreso?.Report(Entidades.MensajeSalidaDespliegue.Crear(nivel, texto, esResumen));

        private static void ReportarEstado(IProgress<Entidades.MensajeSalidaDespliegue> progreso, Entidades.Sistema sistema, Entidades.EstadoSistemaDespliegue estado) =>
            progreso?.Report(Entidades.MensajeSalidaDespliegue.CambioDeEstado(sistema.Codigo, estado));

        private static void ReportarInicioEtapa(IProgress<Entidades.MensajeSalidaDespliegue> progreso, Entidades.EtapaProgreso etapa, string texto) =>
            progreso?.Report(Entidades.MensajeSalidaDespliegue.InicioDeEtapa(etapa, texto));

        /// <summary>
        /// Streaming en vivo de una línea de stdout/stderr de git.exe o
        /// MSBuild.exe: se clasifica como Error si tiene pinta de serlo
        /// ("fatal:", "error CSxxxx", etc.), si no como Debug — nunca marcado
        /// como resumen, así que solo llega al panel de salida detallado, no
        /// al indicador de "Progreso del despliegue".
        /// </summary>
        private static void ReportarSalidaDeProceso(IProgress<Entidades.MensajeSalidaDespliegue> progreso, string linea)
        {
            // git y MSBuild emiten líneas en blanco (o solo espacios) como
            // separadores visuales de su propia salida — MensajeSalidaDespliegue
            // exige texto no vacío (Guard.ContraNuloOVacio usa IsNullOrWhiteSpace),
            // así que hay que descartarlas acá, no solo las realmente vacías.
            if (progreso == null || string.IsNullOrWhiteSpace(linea))
                return;

            var nivel = ParecelineaDeError(linea) ? Entidades.NivelMensajeSalida.Error : Entidades.NivelMensajeSalida.Debug;
            progreso.Report(Entidades.MensajeSalidaDespliegue.Crear(nivel, linea));
        }

        private static bool ParecelineaDeError(string linea) =>
            linea.IndexOf("fatal:", StringComparison.OrdinalIgnoreCase) >= 0 || PatronLineaDeError.IsMatch(linea);

        // .NET Core+ ya no valida caracteres inválidos en Path.Combine (.NET Framework sí);
        // se valida explícitamente para conservar el comportamiento esperado.
        private static string CombinarRutaValidada(params string[] partes)
        {
            var invalidos = Path.GetInvalidPathChars();
            foreach (var parte in partes)
            {
                if (parte != null && (parte.IndexOfAny(invalidos) >= 0 || parte.IndexOf((char)34) >= 0))
                    throw new ArgumentException("La ruta contiene caracteres no válidos.");
            }
            return Path.Combine(partes);
        }

        private static string PrimeraLinea(string texto) =>
            string.IsNullOrEmpty(texto) ? texto : texto.Split(new[] { Environment.NewLine, "\n" }, StringSplitOptions.None)[0];
    }
}
