using System;
using System.Data;
using System.Threading;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using Microsoft.Data.SqlClient;

namespace GocDeployManager.Infrastructure.SqlServer
{
    /// <summary>
    /// Un registro por ambiente en la tabla DespliegueEnCurso (la base es lo único que comparten todos los equipos).
    /// El dueño renueva un "latido" cada pocos segundos; si un equipo se apaga o la aplicación se cierra a la fuerza,
    /// el latido deja de renovarse y pasado el vencimiento otro operador puede tomar el ambiente. Las horas se toman del
    /// servidor SQL, no de cada PC, para que los relojes distintos no importen.
    /// La tabla se crea sola si no existe (igual que RamaConfigurada); si el login no puede, el bloqueo queda "no disponible".
    /// </summary>
    public sealed class SqlServerBloqueoDespliegue : IBloqueoDespliegue
    {
        private const int InterbloqueoSql = 1205;
        private const int MaximoReintentos = 4;

        private const string SqlCrearTabla = @"
            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DespliegueEnCurso')
            BEGIN
                CREATE TABLE DespliegueEnCurso (
                    Ambiente            NVARCHAR(100)       NOT NULL PRIMARY KEY,
                    Token               UNIQUEIDENTIFIER    NOT NULL,
                    UsuarioAplicacion   NVARCHAR(100)       NOT NULL,
                    Equipo              NVARCHAR(100)       NOT NULL,
                    InicioUtc           DATETIME2           NOT NULL,
                    LatidoUtc           DATETIME2           NOT NULL
                );
            END";

        private readonly string _cadenaConexion;
        private readonly TimeSpan _intervaloLatido;
        private readonly TimeSpan _vencimiento;

        /// <param name="intervaloLatido">Cada cuánto el dueño demuestra que sigue vivo (30 s por defecto).</param>
        /// <param name="vencimiento">Sin latido durante este tiempo, el dueño se considera caído (2 min por defecto).</param>
        public SqlServerBloqueoDespliegue(string cadenaConexion, TimeSpan? intervaloLatido = null, TimeSpan? vencimiento = null)
        {
            _cadenaConexion = Guard.ContraNuloOVacio(cadenaConexion, nameof(cadenaConexion));
            _intervaloLatido = intervaloLatido ?? TimeSpan.FromSeconds(30);
            _vencimiento = vencimiento ?? TimeSpan.FromMinutes(2);
        }

        public ResultadoBloqueo Adquirir(string ambiente, string usuarioAplicacion, string equipo)
        {
            Guard.ContraNuloOVacio(ambiente, nameof(ambiente));
            Guard.ContraNuloOVacio(usuarioAplicacion, nameof(usuarioAplicacion));
            Guard.ContraNuloOVacio(equipo, nameof(equipo));

            var token = Guid.NewGuid();

            for (var intento = 0; ; intento++)
            {
                try
                {
                    var ocupadoPor = IntentarAdquirir(ambiente, usuarioAplicacion, equipo, token);
                    return ocupadoPor == null
                        ? ResultadoBloqueo.Adquirido(CrearLiberador(ambiente, token))
                        : ResultadoBloqueo.Ocupado(ocupadoPor);
                }
                catch (SqlException ex) when (ex.Number == InterbloqueoSql && intento < MaximoReintentos)
                {
                    // Dos operadores pidieron a la vez y el motor eligió una víctima: se reintenta.
                    Thread.Sleep(100 * (intento + 1));
                }
                catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
                {
                    return ResultadoBloqueo.Ocupado($"El ambiente '{ambiente}' está siendo usado por otro operador.");
                }
                catch (Exception ex)
                {
                    return ResultadoBloqueo.NoDisponible(
                        $"No se pudo verificar si otro operador está usando '{ambiente}': {ex.Message} " +
                        "(si falta la tabla DespliegueEnCurso, ejecute sql/schema-sql-server.sql).");
                }
            }
        }

        /// <returns>Null si el ambiente quedó tomado; si no, el mensaje que indica quién lo tiene.</returns>
        private string IntentarAdquirir(string ambiente, string usuarioAplicacion, string equipo, Guid token)
        {
            using (var conexion = new SqlConnection(_cadenaConexion))
            {
                conexion.Open();
                Ejecutar(conexion, null, SqlCrearTabla);

                using (var transaccion = conexion.BeginTransaction(IsolationLevel.Serializable))
                {
                    // Un dueño sin latido reciente se considera caído: se libera su ambiente.
                    Ejecutar(conexion, transaccion,
                        "DELETE FROM DespliegueEnCurso WHERE Ambiente = @a AND DATEDIFF(SECOND, LatidoUtc, SYSUTCDATETIME()) > @venc",
                        ("@a", ambiente), ("@venc", (int)_vencimiento.TotalSeconds));

                    var insertadas = Ejecutar(conexion, transaccion, @"
                        INSERT INTO DespliegueEnCurso (Ambiente, Token, UsuarioAplicacion, Equipo, InicioUtc, LatidoUtc)
                        SELECT @a, @t, @u, @e, SYSUTCDATETIME(), SYSUTCDATETIME()
                        WHERE NOT EXISTS (SELECT 1 FROM DespliegueEnCurso WITH (UPDLOCK, HOLDLOCK) WHERE Ambiente = @a)",
                        ("@a", ambiente), ("@t", token), ("@u", usuarioAplicacion), ("@e", equipo));

                    var dueno = insertadas == 0 ? LeerDueno(conexion, transaccion, ambiente) : null;
                    transaccion.Commit();
                    return dueno;
                }
            }
        }

        private static string LeerDueno(SqlConnection conexion, SqlTransaction transaccion, string ambiente)
        {
            using (var comando = conexion.CreateCommand())
            {
                comando.Transaction = transaccion;
                comando.CommandText = "SELECT UsuarioAplicacion, Equipo, InicioUtc FROM DespliegueEnCurso WHERE Ambiente = @a";
                comando.Parameters.AddWithValue("@a", ambiente);
                using (var lector = comando.ExecuteReader())
                {
                    if (lector.Read())
                    {
                        var desde = DateTime.SpecifyKind((DateTime)lector["InicioUtc"], DateTimeKind.Utc).ToLocalTime();
                        return $"El ambiente '{ambiente}' está siendo desplegado por {lector["UsuarioAplicacion"]} desde {lector["Equipo"]} " +
                               $"(desde las {desde:HH:mm}). Espere a que termine e inténtelo de nuevo.";
                    }
                }
            }

            return $"El ambiente '{ambiente}' está siendo usado por otro operador. Espere a que termine e inténtelo de nuevo.";
        }

        private Action CrearLiberador(string ambiente, Guid token)
        {
            var candado = new object();
            var activo = true;

            var temporizador = new Timer(_ =>
            {
                lock (candado)
                {
                    if (!activo) return;
                    try
                    {
                        using (var conexion = new SqlConnection(_cadenaConexion))
                        {
                            conexion.Open();
                            Ejecutar(conexion, null, "UPDATE DespliegueEnCurso SET LatidoUtc = SYSUTCDATETIME() WHERE Ambiente = @a AND Token = @t",
                                ("@a", ambiente), ("@t", token));
                        }
                    }
                    catch (Exception)
                    {
                        // Una falla pasajera de red no debe tumbar el despliegue: se reintenta en el próximo latido.
                    }
                }
            }, null, _intervaloLatido, _intervaloLatido);

            return () =>
            {
                lock (candado)
                {
                    if (!activo) return;
                    activo = false;
                }

                temporizador.Dispose();
                try
                {
                    using (var conexion = new SqlConnection(_cadenaConexion))
                    {
                        conexion.Open();
                        Ejecutar(conexion, null, "DELETE FROM DespliegueEnCurso WHERE Ambiente = @a AND Token = @t",
                            ("@a", ambiente), ("@t", token));
                    }
                }
                catch (Exception)
                {
                    // Si no se pudo borrar, el vencimiento del latido libera el ambiente.
                }
            };
        }

        private static int Ejecutar(SqlConnection conexion, SqlTransaction transaccion, string sql, params (string Nombre, object Valor)[] parametros)
        {
            using (var comando = conexion.CreateCommand())
            {
                comando.Transaction = transaccion;
                comando.CommandText = sql;
                foreach (var p in parametros)
                    comando.Parameters.AddWithValue(p.Nombre, p.Valor);
                return comando.ExecuteNonQuery();
            }
        }
    }
}
