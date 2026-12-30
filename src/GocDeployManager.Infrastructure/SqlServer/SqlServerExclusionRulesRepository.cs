using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using Microsoft.Data.SqlClient;
using Newtonsoft.Json;

namespace GocDeployManager.Infrastructure.SqlServer
{
    /// <summary>
    /// Reglas de exclusión compartidas por todos los operadores, en la tabla ReglaExclusion. Antes eran un
    /// ExclusionRules.json por equipo, de modo que cada PC podía proteger archivos distintos. La tabla se crea sola la
    /// primera vez (como RamaConfigurada) y se **siembra una única vez**: con el JSON local del equipo que la crea, si
    /// existe, o con «web.config». Un administrador que luego deje la lista vacía no la vuelve a ver sembrada.
    /// </summary>
    public sealed class SqlServerExclusionRulesRepository : IExclusionRulesRepository
    {
        private readonly string _cadenaConexion;
        private readonly string _rutaJsonHeredado;

        /// <param name="rutaJsonHeredado">ExclusionRules.json de versiones anteriores; solo se lee al crear la tabla.</param>
        public SqlServerExclusionRulesRepository(string cadenaConexion, string rutaJsonHeredado = null)
        {
            _cadenaConexion = Guard.ContraNuloOVacio(cadenaConexion, nameof(cadenaConexion));
            _rutaJsonHeredado = rutaJsonHeredado;
        }

        public IReadOnlyList<string> ObtenerPatrones()
        {
            var patrones = new List<string>();

            using (var conexion = AbrirConexionConTabla())
            using (var comando = conexion.CreateCommand())
            {
                comando.CommandText = "SELECT Patron FROM ReglaExclusion ORDER BY Orden";
                using (var lector = comando.ExecuteReader())
                {
                    while (lector.Read())
                        patrones.Add((string)lector["Patron"]);
                }
            }

            return patrones.AsReadOnly();
        }

        public void Guardar(IReadOnlyList<string> patrones)
        {
            Guard.ContraNulo(patrones, nameof(patrones));

            using (var conexion = AbrirConexionConTabla())
            using (var transaccion = conexion.BeginTransaction())
            {
                using (var borrar = conexion.CreateCommand())
                {
                    borrar.Transaction = transaccion;
                    borrar.CommandText = "DELETE FROM ReglaExclusion";
                    borrar.ExecuteNonQuery();
                }

                for (var i = 0; i < patrones.Count; i++)
                {
                    using (var comando = conexion.CreateCommand())
                    {
                        comando.Transaction = transaccion;
                        comando.CommandText = "INSERT INTO ReglaExclusion (Orden, Patron) VALUES (@orden, @patron)";
                        comando.Parameters.AddWithValue("@orden", i + 1);
                        comando.Parameters.AddWithValue("@patron", patrones[i]);
                        comando.ExecuteNonQuery();
                    }
                }

                transaccion.Commit();
            }
        }

        private SqlConnection AbrirConexionConTabla()
        {
            var conexion = new SqlConnection(_cadenaConexion);
            conexion.Open();

            try
            {
                var semilla = LeerSemilla();
                var sql = new StringBuilder(@"
                    IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ReglaExclusion')
                    BEGIN
                        CREATE TABLE ReglaExclusion (
                            Orden   INT             NOT NULL PRIMARY KEY,
                            Patron  NVARCHAR(200)   NOT NULL UNIQUE
                        );");
                for (var i = 0; i < semilla.Count; i++)
                    sql.Append($" INSERT INTO ReglaExclusion (Orden, Patron) VALUES ({i + 1}, @p{i});");
                sql.Append(" END");

                using (var comando = conexion.CreateCommand())
                {
                    comando.CommandText = sql.ToString();
                    for (var i = 0; i < semilla.Count; i++)
                        comando.Parameters.AddWithValue("@p" + i, semilla[i]);
                    comando.ExecuteNonQuery();
                }
            }
            catch (SqlException ex)
            {
                conexion.Dispose();
                throw new InvalidOperationException(
                    "No existe la tabla ReglaExclusion y el usuario de la base de datos no pudo crearla. " +
                    "Ejecuta sql/schema-sql-server.sql contra esta base (" + ex.Message + ").", ex);
            }

            return conexion;
        }

        private List<string> LeerSemilla()
        {
            var porDefecto = new List<string> { "web.config" };
            if (string.IsNullOrWhiteSpace(_rutaJsonHeredado) || !File.Exists(_rutaJsonHeredado))
                return porDefecto;

            try
            {
                var heredados = JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(_rutaJsonHeredado));
                var limpios = new List<string>();
                foreach (var p in heredados ?? new List<string>())
                {
                    var t = p?.Trim();
                    if (!string.IsNullOrEmpty(t) && t.Length <= 200 && !limpios.Exists(x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase)))
                        limpios.Add(t);
                }
                return limpios;
            }
            catch (Exception)
            {
                return porDefecto; // JSON ilegible: se parte de la regla mínima de seguridad
            }
        }
    }
}
