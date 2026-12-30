using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;

namespace GocDeployManager.Application.Exclusiones
{
    /// <summary>
    /// Administración de las reglas de exclusión (pestaña «Exclusiones» de Configuración, solo Administrador).
    /// Un patrón es un nombre de archivo con comodines (* y ?), p. ej. «web.config» o «*.config»: si el archivo ya existe
    /// en el destino, el despliegue no lo sobrescribe ni lo borra.
    /// </summary>
    public sealed class ReglasExclusionService
    {
        public const int LongitudMaxima = 200;
        public const string ArchivoCritico = "web.config";

        private readonly IExclusionRulesRepository _reglas;
        private readonly IAppLogger _logger;

        public ReglasExclusionService(IExclusionRulesRepository reglas, IAppLogger logger)
        {
            _reglas = Guard.ContraNulo(reglas, nameof(reglas));
            _logger = Guard.ContraNulo(logger, nameof(logger));
        }

        public IReadOnlyList<string> ObtenerTodas() => _reglas.ObtenerPatrones();

        public Result Guardar(IEnumerable<string> patrones, string usuario)
        {
            Guard.ContraNulo(patrones, nameof(patrones));

            var limpios = patrones.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();

            foreach (var patron in limpios)
            {
                var validacion = ValidarPatron(patron);
                if (validacion.IsFailure)
                    return validacion;
            }

            var repetido = limpios.GroupBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (repetido != null)
                return Result.Fail($"El patrón «{repetido.Key}» está repetido en la lista.");

            var anteriores = _reglas.ObtenerPatrones();
            _reglas.Guardar(limpios);
            _logger.Info($"Reglas de exclusión modificadas por {usuario ?? "(desconocido)"}: [{string.Join(", ", anteriores)}] -> [{string.Join(", ", limpios)}]");
            return Result.Ok();
        }

        public static Result ValidarPatron(string patron)
        {
            if (string.IsNullOrWhiteSpace(patron))
                return Result.Fail("El patrón no puede estar vacío.");

            patron = patron.Trim();
            if (patron.Length > LongitudMaxima)
                return Result.Fail($"El patrón «{patron}» supera los {LongitudMaxima} caracteres.");

            // Solo se compara contra nombres de archivo: nada de carpetas ni caracteres que Windows no admite en un nombre.
            var invalidos = Path.GetInvalidFileNameChars().Where(c => c != '*' && c != '?');
            if (patron.IndexOfAny(invalidos.ToArray()) >= 0)
                return Result.Fail($"El patrón «{patron}» no es un nombre de archivo válido (no use \\ / : \" < > | ni rutas; solo el nombre, con * y ? como comodines).");

            // "*", "*.*" o "?" protegerían TODOS los archivos: el despliegue no actualizaría nada.
            if (patron.All(c => c == '*' || c == '?' || c == '.'))
                return Result.Fail($"El patrón «{patron}» coincide con cualquier archivo y el despliegue dejaría de actualizar el ambiente. Indique al menos parte del nombre (p. ej. «*.config»).");

            return Result.Ok();
        }

        /// <summary>¿Alguno de los patrones protegería el archivo con ese nombre?</summary>
        public static bool Protege(IEnumerable<string> patrones, string nombreArchivo) =>
            patrones.Any(p => !string.IsNullOrWhiteSpace(p) &&
                Regex.IsMatch(nombreArchivo, "^" + Regex.Escape(p.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase));
    }
}
