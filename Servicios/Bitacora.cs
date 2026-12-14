using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    /// <summary>Deja constancia de quién hizo qué. Úsala en toda operación importante.</summary>
    public static class Bitacora
    {
        public static void Registrar(Sesion? quien, string modulo, string accion, string? detalle = null, Consulta? tx = null)
        {
            const string sql = "INSERT INTO Bitacora (IdUsuario, Usuario, Modulo, Accion, Detalle) VALUES (@u, @n, @m, @a, @d)";
            var p = new (string, object?)[]
            {
                ("@u", quien?.IdUsuario), ("@n", quien?.Usuario), ("@m", modulo), ("@a", accion), ("@d", detalle)
            };
            if (tx != null) tx.Ejecutar(sql, p); else Db.Ejecutar(sql, p);
        }
    }
}
