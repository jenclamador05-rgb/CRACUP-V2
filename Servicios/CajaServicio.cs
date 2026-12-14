using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    /// <summary>Todo el dinero entra y sale por aquí (LibroCaja).</summary>
    public static class CajaServicio
    {
        public static decimal Saldo(Consulta? c = null) =>
            (c ?? Db.Directa()).Escalar<decimal>("SELECT Saldo FROM vw_SaldoCaja");

        /// <summary>Anota un movimiento. Se llama siempre dentro de la transacción de quien mueve el dinero.</summary>
        public static void Registrar(Consulta c, Sesion s, string concepto, decimal entrada, decimal salida, string origen, int? idOrigen)
        {
            c.Ejecutar(@"INSERT INTO LibroCaja (Concepto, Entrada, Salida, Origen, IdOrigen, IdUsuario)
                         VALUES (@c, @e, @s, @o, @i, @u)",
                ("@c", concepto), ("@e", entrada), ("@s", salida), ("@o", origen), ("@i", idOrigen), ("@u", s.IdUsuario));
        }
    }
}
