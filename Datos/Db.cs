using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.SqlClient;

namespace CajaRuralV2.Datos
{
    /// <summary>
    /// Acceso a SQL Server. Siempre con parámetros:
    ///   Db.Tabla("SELECT * FROM Socios WHERE Identidad = @i", ("@i", identidad));
    /// Para varias operaciones que deben guardarse TODAS o NINGUNA:
    ///   Db.Transaccion(tx => { tx.Ejecutar(...); tx.Ejecutar(...); });
    /// </summary>
    public static class Db
    {
        private static string? _cadena;

        public static string Cadena
        {
            get
            {
                if (_cadena != null) return _cadena;

                // Si tu SQL Server tiene otro nombre, crea %AppData%\CajaRuralV2\conexion.txt con la cadena
                string archivo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                              "CajaRuralV2", "conexion.txt");
                _cadena = File.Exists(archivo)
                    ? File.ReadAllText(archivo).Trim()
                    : "Server=.;Database=CajaRuralV2DB;Trusted_Connection=True;TrustServerCertificate=True;";
                return _cadena;
            }
        }

        /// <summary>Consultas sueltas (cada una abre y cierra su conexión). Útil cuando una función acepta Consulta? opcional.</summary>
        public static Consulta Directa() => new Consulta(null, null);

        public static List<Dictionary<string, object?>> Tabla(string sql, params (string, object?)[] p) => new Consulta(null, null).Tabla(sql, p);
        public static Dictionary<string, object?>? Fila(string sql, params (string, object?)[] p) => new Consulta(null, null).Fila(sql, p);
        public static T Escalar<T>(string sql, params (string, object?)[] p) => new Consulta(null, null).Escalar<T>(sql, p);
        public static int Ejecutar(string sql, params (string, object?)[] p) => new Consulta(null, null).Ejecutar(sql, p);

        /// <summary>Ejecuta todo dentro de una transacción: si algo falla, no se guarda nada.</summary>
        public static void Transaccion(Action<Consulta> trabajo)
        {
            using var con = new SqlConnection(Cadena);
            con.Open();
            using var tx = con.BeginTransaction();
            try
            {
                trabajo(new Consulta(con, tx));
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static T Transaccion<T>(Func<Consulta, T> trabajo)
        {
            T resultado = default!;
            Transaccion(c => resultado = trabajo(c));
            return resultado;
        }
    }

    /// <summary>Una "sesión de consultas": con conexión propia o dentro de una transacción.</summary>
    public class Consulta
    {
        private readonly SqlConnection? _con;
        private readonly SqlTransaction? _tx;

        internal Consulta(SqlConnection? con, SqlTransaction? tx) { _con = con; _tx = tx; }

        private T Usar<T>(string sql, (string, object?)[] p, Func<SqlCommand, T> accion)
        {
            if (_con != null)
            {
                using var cmd = Preparar(_con, _tx, sql, p);
                return accion(cmd);
            }
            using var con = new SqlConnection(Db.Cadena);
            con.Open();
            using var cmd2 = Preparar(con, null, sql, p);
            return accion(cmd2);
        }

        private static SqlCommand Preparar(SqlConnection con, SqlTransaction? tx, string sql, (string, object?)[] p)
        {
            var cmd = new SqlCommand(sql, con, tx);
            foreach (var (nombre, valor) in p)
                cmd.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
            return cmd;
        }

        public List<Dictionary<string, object?>> Tabla(string sql, params (string, object?)[] p) =>
            Usar(sql, p, cmd =>
            {
                var filas = new List<Dictionary<string, object?>>();
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var fila = new Dictionary<string, object?>();
                    for (int i = 0; i < r.FieldCount; i++)
                        fila[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                    filas.Add(fila);
                }
                return filas;
            });

        public Dictionary<string, object?>? Fila(string sql, params (string, object?)[] p)
        {
            var t = Tabla(sql, p);
            return t.Count > 0 ? t[0] : null;
        }

        public T Escalar<T>(string sql, params (string, object?)[] p) =>
            Usar(sql, p, cmd =>
            {
                object? v = cmd.ExecuteScalar();
                if (v == null || v is DBNull) return default!;
                return (T)Convert.ChangeType(v, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
            });

        public int Ejecutar(string sql, params (string, object?)[] p) => Usar(sql, p, cmd => cmd.ExecuteNonQuery());
    }
}
