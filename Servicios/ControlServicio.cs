using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    public record ClientePeticion(int? IdCliente, string? Identidad, string? Nombres, string? Apellidos, string? Telefono, string? Direccion, bool EsSocio);
    public record AportePeticion(int IdCliente, string? Tipo, decimal Monto, string? Fecha);
    public record MovimientoPeticion(string? Tipo, string? Origen, string? Concepto, decimal Monto);
    public record UsuarioPeticion(int? IdUsuario, string? NombreUsuario, string? NombreCompleto, string? Rol, string? Clave);

    /// <summary>Ciclo 3: clientes y socios, aportaciones, libro de caja, reportes, panel, usuarios y bitácora.</summary>
    public static class ControlServicio
    {
        // ================================================================ clientes
        public static List<Dictionary<string, object?>> Clientes(string? buscar) =>
            Db.Tabla(@"SELECT IdCliente, Identidad, Nombres, Apellidos, Telefono, Direccion, EsSocio, Activo, FechaIngreso
                       FROM Clientes
                       WHERE (@b IS NULL OR Nombres + ' ' + Apellidos LIKE '%' + @b + '%' OR Identidad LIKE '%' + @b + '%')
                       ORDER BY Apellidos, Nombres", ("@b", Ayudas.Texto(buscar)));

        public static int GuardarCliente(Sesion s, ClientePeticion p)
        {
            string? identidad = Ayudas.Texto(p.Identidad);
            Ayudas.ExigirIdentidad(identidad, "la persona");
            string nombres = Ayudas.Texto(p.Nombres) ?? throw new ErrorNegocio("Escriba los nombres.");
            string apellidos = Ayudas.Texto(p.Apellidos) ?? throw new ErrorNegocio("Escriba los apellidos.");
            if (nombres.Length > 80 || apellidos.Length > 80) throw new ErrorNegocio("Nombres y apellidos: máximo 80 letras cada uno.");
            string? tel = Ayudas.Texto(p.Telefono);
            Ayudas.ValidarTelefono(tel);
            string? dir = Ayudas.Texto(p.Direccion);
            if (dir != null && dir.Length > 200) throw new ErrorNegocio("La dirección es muy larga (máximo 200 letras).");

            return Db.Transaccion(c =>
            {
                int repetido = c.Escalar<int>("SELECT COUNT(*) FROM Clientes WHERE Identidad = @i AND IdCliente <> @id",
                                              ("@i", identidad), ("@id", p.IdCliente ?? 0));
                if (repetido > 0) throw new ErrorNegocio("Ya existe una persona con esa identidad.");

                if (p.IdCliente == null)
                {
                    int id = c.Escalar<int>(@"INSERT INTO Clientes (Identidad, Nombres, Apellidos, Telefono, Direccion, EsSocio)
                                              VALUES (@i, @n, @a, @t, @d, @s); SELECT CAST(SCOPE_IDENTITY() AS INT)",
                                            ("@i", identidad), ("@n", nombres), ("@a", apellidos), ("@t", tel), ("@d", dir), ("@s", p.EsSocio));
                    Bitacora.Registrar(s, "Control", "Cliente registrado", $"{nombres} {apellidos} ({(p.EsSocio ? "socio" : "particular")})", c);
                    return id;
                }

                var actual = c.Fila("SELECT EsSocio FROM Clientes WHERE IdCliente = @id", ("@id", p.IdCliente));
                if (actual == null) throw new ErrorNegocio("La persona no existe.");
                if ((bool)actual["EsSocio"]! && !p.EsSocio &&
                    c.Escalar<int>("SELECT COUNT(*) FROM AportesSocio WHERE IdCliente = @id", ("@id", p.IdCliente)) > 0)
                    throw new ErrorNegocio("No se puede dejar de ser socio: ya tiene aportaciones o ahorros registrados.");

                c.Ejecutar(@"UPDATE Clientes SET Identidad = @i, Nombres = @n, Apellidos = @a, Telefono = @t, Direccion = @d, EsSocio = @s
                             WHERE IdCliente = @id",
                           ("@i", identidad), ("@n", nombres), ("@a", apellidos), ("@t", tel), ("@d", dir), ("@s", p.EsSocio), ("@id", p.IdCliente));
                Bitacora.Registrar(s, "Control", "Cliente actualizado", $"{nombres} {apellidos}", c);
                return p.IdCliente.Value;
            });
        }

        public static void CambiarEstadoCliente(Sesion s, int id, bool activo)
        {
            Db.Transaccion(c =>
            {
                if (!activo && c.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE IdCliente = @i AND Estado IN ('Solicitado','Aprobado','Activo')", ("@i", id)) > 0)
                    throw new ErrorNegocio("No se puede desactivar: tiene préstamos o solicitudes en curso.");
                if (c.Ejecutar("UPDATE Clientes SET Activo = @a WHERE IdCliente = @i", ("@a", activo), ("@i", id)) == 0)
                    throw new ErrorNegocio("La persona no existe.");
                Bitacora.Registrar(s, "Control", activo ? "Cliente activado" : "Cliente desactivado", $"#{id}", c);
            });
        }

        // ================================================================ aportaciones y ahorros
        public static void RegistrarAporte(Sesion s, AportePeticion p)
        {
            if (p.Tipo != "Aportacion" && p.Tipo != "Ahorro") throw new ErrorNegocio("Elija si es aportación o ahorro.");
            if (p.Monto <= 0) throw new ErrorNegocio("El monto debe ser mayor que cero.");
            DateTime fecha = Ayudas.Fecha(p.Fecha) ?? DateTime.Today;
            if (fecha > DateTime.Today) throw new ErrorNegocio("La fecha no puede ser futura.");
            decimal monto = Ayudas.Redondear(p.Monto);

            Db.Transaccion(c =>
            {
                var cli = c.Fila("SELECT Nombres + ' ' + Apellidos AS Nombre, EsSocio, Activo FROM Clientes WHERE IdCliente = @i", ("@i", p.IdCliente));
                if (cli == null || !(bool)cli["Activo"]!) throw new ErrorNegocio("Seleccione un socio activo.");
                if (!(bool)cli["EsSocio"]!) throw new ErrorNegocio("Solo los socios pueden aportar o ahorrar.");

                int id = c.Escalar<int>(@"INSERT INTO AportesSocio (IdCliente, Tipo, Fecha, Monto, IdUsuario) VALUES (@c, @t, @f, @m, @u);
                                          SELECT CAST(SCOPE_IDENTITY() AS INT)",
                                        ("@c", p.IdCliente), ("@t", p.Tipo), ("@f", fecha), ("@m", monto), ("@u", s.IdUsuario));
                string etiqueta = p.Tipo == "Aportacion" ? "Aportación" : "Ahorro";
                CajaServicio.Registrar(c, s, $"{etiqueta} de {cli["Nombre"]}", monto, 0, p.Tipo, id);
                Bitacora.Registrar(s, "Control", etiqueta + " registrada", $"{cli["Nombre"]}: {Ayudas.Lempiras(monto)}", c);
            });
        }

        public static List<Dictionary<string, object?>> Aportes() =>
            Db.Tabla(@"SELECT TOP 100 a.IdAporte, a.Fecha, c.Nombres + ' ' + c.Apellidos AS Socio, a.Tipo, a.Monto
                       FROM AportesSocio a JOIN Clientes c ON c.IdCliente = a.IdCliente ORDER BY a.IdAporte DESC");

        public static List<Dictionary<string, object?>> SaldosSocios() =>
            Db.Tabla("SELECT IdCliente, Socio, Aportaciones, Ahorros FROM vw_SaldosSocio ORDER BY Socio");

        // ================================================================ libro de caja
        public static object LibroCaja(string? desde, string? hasta, string? origen)
        {
            DateTime? d = Ayudas.Fecha(desde), h = Ayudas.Fecha(hasta);
            var filas = Db.Tabla(@"SELECT TOP 500 IdMovimiento, FechaHora, Concepto, Entrada, Salida, Origen, Usuario, Saldo
                                   FROM vw_LibroCaja
                                   WHERE (@d IS NULL OR FechaHora >= @d)
                                     AND (@h IS NULL OR FechaHora < DATEADD(DAY, 1, @h))
                                     AND (@o IS NULL OR Origen = @o)
                                   ORDER BY FechaHora DESC, IdMovimiento DESC",
                                 ("@d", d), ("@h", h), ("@o", Ayudas.Texto(origen)));
            return new { saldo = CajaServicio.Saldo(), movimientos = filas };
        }

        /// <summary>Saldos iniciales y ajustes (por ejemplo, el dinero con que ya contaba la caja al empezar a usar el sistema).</summary>
        public static void MovimientoManual(Sesion s, MovimientoPeticion p)
        {
            if (p.Tipo != "Entrada" && p.Tipo != "Salida") throw new ErrorNegocio("Elija si es entrada o salida.");
            if (p.Origen != "CapitalInicial" && p.Origen != "Ajuste") throw new ErrorNegocio("Origen no válido.");
            if (p.Origen == "CapitalInicial" && p.Tipo != "Entrada") throw new ErrorNegocio("El capital inicial es una entrada.");
            string concepto = Ayudas.Texto(p.Concepto) ?? throw new ErrorNegocio("Escriba el concepto.");
            if (concepto.Length > 150) throw new ErrorNegocio("El concepto es muy largo (máximo 150 letras).");
            if (p.Monto <= 0) throw new ErrorNegocio("El monto debe ser mayor que cero.");
            decimal monto = Ayudas.Redondear(p.Monto);

            Db.Transaccion(c =>
            {
                if (p.Origen == "CapitalInicial" && c.Escalar<int>("SELECT COUNT(*) FROM LibroCaja WHERE Origen = 'CapitalInicial'") > 0)
                    throw new ErrorNegocio("El capital inicial ya fue registrado. Use \"Ajuste\" para otros saldos.");
                if (p.Tipo == "Salida" && monto > CajaServicio.Saldo(c))
                    throw new ErrorNegocio("La salida es mayor que el saldo de la caja.");
                CajaServicio.Registrar(c, s, concepto, p.Tipo == "Entrada" ? monto : 0, p.Tipo == "Salida" ? monto : 0, p.Origen!, null);
                Bitacora.Registrar(s, "Control", p.Origen == "CapitalInicial" ? "Capital inicial" : "Ajuste de caja", $"{p.Tipo}: {concepto} – {Ayudas.Lempiras(monto)}", c);
            });
        }

        // ================================================================ reportes
        public static object ReporteVentas(string? desde, string? hasta)
        {
            DateTime? d = Ayudas.Fecha(desde), h = Ayudas.Fecha(hasta);
            var filas = Db.Tabla(@"SELECT IdJornada, Fecha, Descripcion, Estado, Tickets, Total AS Ventas, Gastos, Ganancia
                                   FROM vw_TotalJornada
                                   WHERE (@d IS NULL OR Fecha >= @d) AND (@h IS NULL OR Fecha <= @h)
                                   ORDER BY Fecha DESC", ("@d", d), ("@h", h));
            return new
            {
                filas,
                totales = new
                {
                    tickets = filas.Sum(f => Convert.ToInt32(f["Tickets"])),
                    ventas = filas.Sum(f => Ayudas.Dec(f["Ventas"])),
                    gastos = filas.Sum(f => Ayudas.Dec(f["Gastos"])),
                    ganancia = filas.Sum(f => Ayudas.Dec(f["Ganancia"]))
                }
            };
        }

        public static object ReporteCartera()
        {
            var filas = CreditoServicio.Activos();
            return new
            {
                filas,
                totales = new
                {
                    prestado = filas.Sum(f => Ayudas.Dec(f["Monto"])),
                    capital = filas.Sum(f => Ayudas.Dec(f["SaldoCapital"])),
                    interes = filas.Sum(f => Ayudas.Dec(f["InteresPendiente"])),
                    mora = filas.Sum(f => Ayudas.Dec(f["MoraPendiente"])),
                    vencido = filas.Sum(f => Ayudas.Dec(f["Vencido"]))
                }
            };
        }

        public static object ReporteAportaciones()
        {
            var filas = SaldosSocios();
            return new
            {
                filas,
                totales = new
                {
                    aportaciones = filas.Sum(f => Ayudas.Dec(f["Aportaciones"])),
                    ahorros = filas.Sum(f => Ayudas.Dec(f["Ahorros"]))
                }
            };
        }

        // ================================================================ panel (dashboard)
        public static object Panel()
        {
            CreditoServicio.ActualizarTodos();
            var cartera = Db.Fila(@"SELECT ISNULL(SUM(SaldoCapital), 0) AS Capital, ISNULL(SUM(Vencido), 0) AS Vencido,
                                           SUM(CASE WHEN Vencido > 0 THEN 1 ELSE 0 END) AS EnMora, COUNT(*) AS Activos
                                    FROM vw_SituacionPrestamo WHERE Estado = 'Activo'")!;
            var aportes = Db.Fila(@"SELECT ISNULL(SUM(Aportaciones), 0) AS Aportaciones, ISNULL(SUM(Ahorros), 0) AS Ahorros FROM vw_SaldosSocio")!;
            return new
            {
                saldoCaja = CajaServicio.Saldo(),
                capitalPrestado = Ayudas.Dec(cartera["Capital"]),
                vencido = Ayudas.Dec(cartera["Vencido"]),
                prestamosActivos = Convert.ToInt32(cartera["Activos"]),
                prestamosEnMora = cartera["EnMora"] == null ? 0 : Convert.ToInt32(cartera["EnMora"]),
                solicitudesPendientes = Db.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE Estado = 'Solicitado'"),
                porDesembolsar = Db.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE Estado = 'Aprobado'"),
                aportaciones = Ayudas.Dec(aportes["Aportaciones"]),
                ahorros = Ayudas.Dec(aportes["Ahorros"]),
                socios = Db.Escalar<int>("SELECT COUNT(*) FROM Clientes WHERE EsSocio = 1 AND Activo = 1"),
                gananciaPorJornada = Db.Tabla(@"SELECT TOP 8 Fecha, Ganancia FROM vw_TotalJornada WHERE Estado = 'Cerrada' ORDER BY Fecha DESC")
                                       .AsEnumerable().Reverse().ToList()
            };
        }

        // ================================================================ usuarios
        public static List<Dictionary<string, object?>> Roles() => Db.Tabla("SELECT Nombre FROM Roles ORDER BY IdRol");

        public static List<Dictionary<string, object?>> Usuarios() =>
            Db.Tabla(@"SELECT u.IdUsuario, u.NombreUsuario, u.NombreCompleto, r.Nombre AS Rol, u.Activo,
                              CASE WHEN u.BloqueadoHasta > SYSDATETIME() THEN 1 ELSE 0 END AS Bloqueado
                       FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol ORDER BY u.NombreUsuario");

        private static void ValidarClave(string? clave)
        {
            if (clave == null || clave.Length < 8 || !clave.Any(char.IsLetter) || !clave.Any(char.IsDigit))
                throw new ErrorNegocio("La contraseña debe tener al menos 8 caracteres, con letras y números.");
        }

        public static void GuardarUsuario(Sesion s, UsuarioPeticion p)
        {
            string nombreCompleto = Ayudas.Texto(p.NombreCompleto) ?? throw new ErrorNegocio("Escriba el nombre completo.");
            if (nombreCompleto.Length > 100) throw new ErrorNegocio("El nombre es muy largo (máximo 100 letras).");
            string rol = Ayudas.Texto(p.Rol) ?? throw new ErrorNegocio("Elija un rol.");
            string? clave = string.IsNullOrEmpty(p.Clave) ? null : p.Clave;

            Db.Transaccion(c =>
            {
                int idRol = c.Escalar<int>("SELECT ISNULL(MAX(IdRol), 0) FROM Roles WHERE Nombre = @r", ("@r", rol));
                if (idRol == 0) throw new ErrorNegocio("Rol no válido.");

                if (p.IdUsuario == null)
                {
                    string usuario = (Ayudas.Texto(p.NombreUsuario) ?? "").ToLowerInvariant();
                    if (!Regex.IsMatch(usuario, @"^[a-z0-9._]{3,30}$"))
                        throw new ErrorNegocio("El usuario debe tener de 3 a 30 letras minúsculas, números, punto o guion bajo.");
                    ValidarClave(clave);
                    if (c.Escalar<int>("SELECT COUNT(*) FROM Usuarios WHERE NombreUsuario = @u", ("@u", usuario)) > 0)
                        throw new ErrorNegocio("Ese nombre de usuario ya existe.");
                    c.Ejecutar("INSERT INTO Usuarios (IdRol, NombreUsuario, NombreCompleto, ClaveHash) VALUES (@r, @u, @n, @h)",
                               ("@r", idRol), ("@u", usuario), ("@n", nombreCompleto), ("@h", Seguridad.Hashear(clave!)));
                    Bitacora.Registrar(s, "Control", "Usuario creado", $"{usuario} ({rol})", c);
                    return;
                }

                var actual = c.Fila("SELECT u.NombreUsuario, r.Nombre AS Rol FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol WHERE u.IdUsuario = @i", ("@i", p.IdUsuario));
                if (actual == null) throw new ErrorNegocio("El usuario no existe.");
                if ((string)actual["Rol"]! == Rol.Presidente && rol != Rol.Presidente &&
                    c.Escalar<int>(@"SELECT COUNT(*) FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol
                                     WHERE r.Nombre = 'Presidente' AND u.Activo = 1 AND u.IdUsuario <> @i", ("@i", p.IdUsuario)) == 0)
                    throw new ErrorNegocio("Debe quedar al menos un Presidente activo.");

                c.Ejecutar("UPDATE Usuarios SET IdRol = @r, NombreCompleto = @n WHERE IdUsuario = @i", ("@r", idRol), ("@n", nombreCompleto), ("@i", p.IdUsuario));
                if (clave != null)
                {
                    ValidarClave(clave);
                    c.Ejecutar("UPDATE Usuarios SET ClaveHash = @h, IntentosFallidos = 0, BloqueadoHasta = NULL WHERE IdUsuario = @i",
                               ("@h", Seguridad.Hashear(clave)), ("@i", p.IdUsuario));
                    Bitacora.Registrar(s, "Control", "Contraseña restablecida", (string)actual["NombreUsuario"]!, c);
                }
                Bitacora.Registrar(s, "Control", "Usuario actualizado", $"{actual["NombreUsuario"]} ({rol})", c);
            });
        }

        public static void CambiarEstadoUsuario(Sesion s, int id, bool activo)
        {
            if (!activo && id == s.IdUsuario) throw new ErrorNegocio("No puede desactivar su propio usuario.");
            Db.Transaccion(c =>
            {
                if (!activo)
                {
                    var u = c.Fila("SELECT r.Nombre AS Rol FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol WHERE u.IdUsuario = @i", ("@i", id));
                    if (u != null && (string)u["Rol"]! == Rol.Presidente &&
                        c.Escalar<int>(@"SELECT COUNT(*) FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol
                                         WHERE r.Nombre = 'Presidente' AND u.Activo = 1 AND u.IdUsuario <> @i", ("@i", id)) == 0)
                        throw new ErrorNegocio("Debe quedar al menos un Presidente activo.");
                }
                if (c.Ejecutar("UPDATE Usuarios SET Activo = @a WHERE IdUsuario = @i", ("@a", activo), ("@i", id)) == 0)
                    throw new ErrorNegocio("El usuario no existe.");
                Bitacora.Registrar(s, "Control", activo ? "Usuario activado" : "Usuario desactivado", $"#{id}", c);
            });
        }

        // ================================================================ bitácora
        public static List<Dictionary<string, object?>> ListarBitacora(string? desde, string? hasta, string? usuario, string? modulo) =>
            Db.Tabla(@"SELECT TOP 300 FechaHora, Usuario, Modulo, Accion, Detalle
                       FROM Bitacora
                       WHERE (@d IS NULL OR FechaHora >= @d)
                         AND (@h IS NULL OR FechaHora < DATEADD(DAY, 1, @h))
                         AND (@u IS NULL OR Usuario LIKE '%' + @u + '%')
                         AND (@m IS NULL OR Modulo = @m)
                       ORDER BY IdBitacora DESC",
                     ("@d", Ayudas.Fecha(desde)), ("@h", Ayudas.Fecha(hasta)), ("@u", Ayudas.Texto(usuario)), ("@m", Ayudas.Texto(modulo)));
    }
}
