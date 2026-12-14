using System;
using System.Collections.Generic;
using System.Linq;
using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    public record LineaTicket(int IdProducto, int Cantidad);

    /// <summary>Ciclo 1: jornada de venta -> tickets -> gastos -> cierre (la ganancia entra a caja).</summary>
    public static class RecaudacionServicio
    {
        private const string Modulo = "Recaudación";

        public static Dictionary<string, object?>? JornadaActual() =>
            Db.Fila("SELECT IdJornada, Fecha, Descripcion, Tickets, Total, Gastos, Ganancia FROM vw_TotalJornada WHERE Estado = 'Abierta'");

        public static List<Dictionary<string, object?>> Productos() =>
            Db.Tabla("SELECT IdProducto, Nombre, PrecioSugerido AS Precio FROM Productos WHERE Activo = 1 ORDER BY Nombre");

        private static int IdJornadaAbierta(Consulta c)
        {
            int id = c.Escalar<int>("SELECT ISNULL(MAX(IdJornada), 0) FROM Jornadas WHERE Estado = 'Abierta'");
            if (id == 0) throw new ErrorNegocio("No hay una jornada abierta. Ábrala primero en \"Jornada de venta\".");
            return id;
        }

        // ---------------------------------------------------------------- jornada
        public static int Abrir(Sesion s, string? fecha, string? descripcion)
        {
            DateTime f = Ayudas.Fecha(fecha) ?? DateTime.Today;
            if (f > DateTime.Today) throw new ErrorNegocio("La fecha de la jornada no puede ser futura.");
            string? desc = Ayudas.Texto(descripcion);
            if (desc != null && desc.Length > 100) throw new ErrorNegocio("La descripción es muy larga (máximo 100 letras).");

            return Db.Transaccion(c =>
            {
                if (c.Escalar<int>("SELECT COUNT(*) FROM Jornadas WHERE Estado = 'Abierta'") > 0)
                    throw new ErrorNegocio("Ya hay una jornada abierta. Ciérrela antes de abrir otra.");
                if (c.Escalar<int>("SELECT COUNT(*) FROM Jornadas WHERE Fecha = @f", ("@f", f)) > 0)
                    throw new ErrorNegocio("Ya existe una jornada con esa fecha.");

                int id = c.Escalar<int>(@"INSERT INTO Jornadas (Fecha, Descripcion, IdUsuarioApertura) VALUES (@f, @d, @u);
                                          SELECT CAST(SCOPE_IDENTITY() AS INT)",
                                        ("@f", f), ("@d", desc), ("@u", s.IdUsuario));
                Bitacora.Registrar(s, Modulo, "Jornada abierta", f.ToString("dd/MM/yyyy"), c);
                return id;
            });
        }

        public static object Cerrar(Sesion s)
        {
            return Db.Transaccion(c =>
            {
                int idJ = IdJornadaAbierta(c);
                decimal ventas = c.Escalar<decimal>("SELECT ISNULL(SUM(Total), 0) FROM Tickets WHERE IdJornada = @j AND Estado = 'Valido'", ("@j", idJ));
                decimal gastos = c.Escalar<decimal>("SELECT ISNULL(SUM(Monto), 0) FROM GastosJornada WHERE IdJornada = @j", ("@j", idJ));
                decimal ganancia = Ayudas.Redondear(ventas - gastos);
                string fecha = Convert.ToDateTime(c.Escalar<DateTime>("SELECT Fecha FROM Jornadas WHERE IdJornada = @j", ("@j", idJ))).ToString("dd/MM/yyyy");

                c.Ejecutar(@"UPDATE Jornadas SET Estado = 'Cerrada', IdUsuarioCierre = @u, FechaCierre = SYSDATETIME(),
                                    TotalVentas = @v, TotalGastos = @g, Ganancia = @n
                             WHERE IdJornada = @j",
                           ("@u", s.IdUsuario), ("@v", ventas), ("@g", gastos), ("@n", ganancia), ("@j", idJ));

                // A caja entra SOLO la ganancia (ventas - gastos)
                if (ganancia > 0)
                    CajaServicio.Registrar(c, s, $"Ganancia de la jornada del {fecha}", ganancia, 0, "Jornada", idJ);
                else if (ganancia < 0)
                    CajaServicio.Registrar(c, s, $"Pérdida de la jornada del {fecha}", 0, -ganancia, "Jornada", idJ);

                Bitacora.Registrar(s, Modulo, "Jornada cerrada", $"{fecha}: ventas {Ayudas.Lempiras(ventas)}, gastos {Ayudas.Lempiras(gastos)}, ganancia {Ayudas.Lempiras(ganancia)}", c);
                return new { ventas, gastos, ganancia };
            });
        }

        public static List<Dictionary<string, object?>> Historial() =>
            Db.Tabla(@"SELECT TOP 100 IdJornada, Fecha, Descripcion, Estado, Tickets, Total AS Ventas, Gastos, Ganancia
                       FROM vw_TotalJornada ORDER BY Fecha DESC, IdJornada DESC");

        // ---------------------------------------------------------------- tickets
        public static object CrearTicket(Sesion s, string? cliente, List<LineaTicket>? lineas)
        {
            if (lineas == null || lineas.Count == 0) throw new ErrorNegocio("El ticket no tiene productos.");
            if (lineas.Any(l => l.Cantidad <= 0 || l.Cantidad > 999)) throw new ErrorNegocio("Cada cantidad debe estar entre 1 y 999.");
            string? cli = Ayudas.Texto(cliente);
            if (cli != null && cli.Length > 80) throw new ErrorNegocio("El nombre del cliente es muy largo (máximo 80 letras).");

            // Si el mismo producto viene dos veces, se suman
            var juntas = lineas.GroupBy(l => l.IdProducto).Select(g => new LineaTicket(g.Key, g.Sum(x => x.Cantidad))).ToList();

            return Db.Transaccion(c =>
            {
                int idJ = IdJornadaAbierta(c);
                decimal total = 0;
                var detalle = new List<(int IdProducto, int Cantidad, decimal Precio)>();
                foreach (var l in juntas)
                {
                    var p = c.Fila("SELECT PrecioSugerido FROM Productos WHERE IdProducto = @p AND Activo = 1", ("@p", l.IdProducto));
                    if (p == null) throw new ErrorNegocio("Uno de los productos ya no está disponible.");
                    decimal precio = Ayudas.Dec(p["PrecioSugerido"]);
                    detalle.Add((l.IdProducto, l.Cantidad, precio));
                    total += precio * l.Cantidad;
                }

                int numero = c.Escalar<int>("SELECT ISNULL(MAX(Numero), 0) + 1 FROM Tickets WHERE IdJornada = @j", ("@j", idJ));
                int idT = c.Escalar<int>(@"INSERT INTO Tickets (IdJornada, Numero, Cliente, Total, IdUsuario) VALUES (@j, @n, @c, @t, @u);
                                           SELECT CAST(SCOPE_IDENTITY() AS INT)",
                                         ("@j", idJ), ("@n", numero), ("@c", cli), ("@t", total), ("@u", s.IdUsuario));
                foreach (var d in detalle)
                    c.Ejecutar("INSERT INTO TicketDetalle (IdTicket, IdProducto, Cantidad, PrecioUnitario) VALUES (@t, @p, @c, @pr)",
                               ("@t", idT), ("@p", d.IdProducto), ("@c", d.Cantidad), ("@pr", d.Precio));

                Bitacora.Registrar(s, Modulo, "Ticket registrado", $"Ticket #{numero} por {Ayudas.Lempiras(total)}", c);
                return new { idTicket = idT, numero, total };
            });
        }

        public static void AnularTicket(Sesion s, int idTicket, string? motivo)
        {
            string m = Ayudas.Texto(motivo) ?? throw new ErrorNegocio("Escriba el motivo de la anulación.");
            if (m.Length > 200) throw new ErrorNegocio("El motivo es muy largo (máximo 200 letras).");

            Db.Transaccion(c =>
            {
                var t = c.Fila(@"SELECT t.Estado, t.Numero, j.Estado AS EstadoJornada
                                 FROM Tickets t JOIN Jornadas j ON j.IdJornada = t.IdJornada WHERE t.IdTicket = @t", ("@t", idTicket));
                if (t == null) throw new ErrorNegocio("El ticket no existe.");
                if ((string)t["Estado"]! != "Valido") throw new ErrorNegocio("Ese ticket ya está anulado.");
                if ((string)t["EstadoJornada"]! != "Abierta") throw new ErrorNegocio("No se puede anular un ticket de una jornada cerrada.");

                c.Ejecutar("UPDATE Tickets SET Estado = 'Anulado', MotivoAnulacion = @m WHERE IdTicket = @t", ("@m", m), ("@t", idTicket));
                Bitacora.Registrar(s, Modulo, "Ticket anulado", $"Ticket #{t["Numero"]}: {m}", c);
            });
        }

        /// <summary>Tickets de una jornada (por defecto, la abierta).</summary>
        public static List<Dictionary<string, object?>> Tickets(int? idJornada)
        {
            int id = idJornada ?? Db.Escalar<int>("SELECT ISNULL(MAX(IdJornada), 0) FROM Jornadas WHERE Estado = 'Abierta'");
            return Db.Tabla(@"SELECT t.IdTicket, t.Numero, t.FechaHora, t.Cliente, t.Total, t.Estado, t.MotivoAnulacion,
                                     (SELECT STRING_AGG(CONCAT(d.Cantidad, ' x ', p.Nombre), ', ')
                                      FROM TicketDetalle d JOIN Productos p ON p.IdProducto = d.IdProducto
                                      WHERE d.IdTicket = t.IdTicket) AS Detalle
                              FROM Tickets t WHERE t.IdJornada = @j ORDER BY t.Numero DESC", ("@j", id));
        }

        // ---------------------------------------------------------------- gastos
        public static void AgregarGasto(Sesion s, string? concepto, decimal monto)
        {
            string c0 = Ayudas.Texto(concepto) ?? throw new ErrorNegocio("Escriba en qué se gastó.");
            if (c0.Length > 120) throw new ErrorNegocio("El concepto es muy largo (máximo 120 letras).");
            if (monto <= 0) throw new ErrorNegocio("El monto del gasto debe ser mayor que cero.");

            Db.Transaccion(c =>
            {
                int idJ = IdJornadaAbierta(c);
                c.Ejecutar("INSERT INTO GastosJornada (IdJornada, Concepto, Monto, IdUsuario) VALUES (@j, @c, @m, @u)",
                           ("@j", idJ), ("@c", c0), ("@m", Ayudas.Redondear(monto)), ("@u", s.IdUsuario));
                Bitacora.Registrar(s, Modulo, "Gasto registrado", $"{c0}: {Ayudas.Lempiras(monto)}", c);
            });
        }

        public static void EliminarGasto(Sesion s, int idGasto)
        {
            Db.Transaccion(c =>
            {
                var g = c.Fila(@"SELECT g.Concepto, g.Monto, j.Estado FROM GastosJornada g JOIN Jornadas j ON j.IdJornada = g.IdJornada
                                 WHERE g.IdGasto = @g", ("@g", idGasto));
                if (g == null) throw new ErrorNegocio("El gasto no existe.");
                if ((string)g["Estado"]! != "Abierta") throw new ErrorNegocio("No se puede quitar un gasto de una jornada cerrada.");
                c.Ejecutar("DELETE FROM GastosJornada WHERE IdGasto = @g", ("@g", idGasto));
                Bitacora.Registrar(s, Modulo, "Gasto eliminado", $"{g["Concepto"]}: {Ayudas.Lempiras(Ayudas.Dec(g["Monto"]))}", c);
            });
        }

        public static List<Dictionary<string, object?>> Gastos()
        {
            int id = Db.Escalar<int>("SELECT ISNULL(MAX(IdJornada), 0) FROM Jornadas WHERE Estado = 'Abierta'");
            return Db.Tabla("SELECT IdGasto, Concepto, Monto FROM GastosJornada WHERE IdJornada = @j ORDER BY IdGasto DESC", ("@j", id));
        }
    }
}
