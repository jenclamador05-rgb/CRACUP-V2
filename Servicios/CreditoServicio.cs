using System;
using System.Collections.Generic;
using System.Globalization;
using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    public record SolicitudPeticion(int IdCliente, decimal Monto, int PlazoMeses, string? Garantia, decimal ValorGarantia,
                                    string? FiadorNombre, string? FiadorIdentidad, string? FiadorTelefono, string? Observacion);

    /// <summary>
    /// Ciclo 2: solicitud -> comité de crédito + visto bueno de los socios -> desembolso (tesorera) -> abonos.
    ///
    /// Cómo se calcula lo que debe el cliente (confirmado por Ada):
    ///  - El interés de cada mes = tasa mensual x saldo de capital que queda (3 % socio, 4 % particular).
    ///    Si el cliente abona a capital, el mes siguiente paga menos interés.
    ///  - El capital se debe completo al final del plazo, pero puede pagarse antes.
    ///  - Si un mes vence sin pagar el interés, se agrega mora (3 % de lo que quedó sin pagar).
    ///  - Cada abono se reparte en este orden: mora, interés y lo que sobra va a capital.
    /// </summary>
    public static class CreditoServicio
    {
        private const string Modulo = "Crédito";

        private static decimal Parametro(Consulta c, string clave) =>
            Convert.ToDecimal(c.Escalar<string>("SELECT Valor FROM Parametros WHERE Clave = @c", ("@c", clave)), CultureInfo.InvariantCulture);

        public static object Tasas()
        {
            var c = Db.Directa();
            return new { socio = Parametro(c, "TasaSocio"), particular = Parametro(c, "TasaParticular"), mora = Parametro(c, "TasaMora") };
        }

        // ================================================================ solicitud
        public static int Solicitar(Sesion s, SolicitudPeticion p)
        {
            return Db.Transaccion(c =>
            {
                var cli = c.Fila("SELECT Identidad, EsSocio, Activo FROM Clientes WHERE IdCliente = @i", ("@i", p.IdCliente));
                if (cli == null || !(bool)cli["Activo"]!) throw new ErrorNegocio("Seleccione un cliente activo.");
                if (p.Monto <= 0) throw new ErrorNegocio("El monto debe ser mayor que cero.");
                if (p.PlazoMeses < 1 || p.PlazoMeses > 360) throw new ErrorNegocio("El plazo debe ser de 1 a 360 meses.");

                string garantia = Ayudas.Texto(p.Garantia) ?? throw new ErrorNegocio("Describa la garantía.");
                if (garantia.Length > 200) throw new ErrorNegocio("La descripción de la garantía es muy larga (máximo 200 letras).");
                if (p.ValorGarantia < p.Monto)
                    throw new ErrorNegocio($"La garantía debe valer al menos lo que se presta ({Ayudas.Lempiras(p.Monto)}).");

                string fiador = Ayudas.Texto(p.FiadorNombre) ?? throw new ErrorNegocio("Escriba el nombre del fiador.");
                string? fiadorId = Ayudas.Texto(p.FiadorIdentidad);
                Ayudas.ExigirIdentidad(fiadorId, "el fiador");
                string? fiadorTel = Ayudas.Texto(p.FiadorTelefono);
                Ayudas.ValidarTelefono(fiadorTel);
                if (fiadorId == (string)cli["Identidad"]!) throw new ErrorNegocio("El fiador no puede ser el mismo cliente.");

                if (c.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE IdCliente = @i AND Estado IN ('Solicitado','Aprobado')", ("@i", p.IdCliente)) > 0)
                    throw new ErrorNegocio("Este cliente ya tiene una solicitud en trámite.");

                bool esSocio = (bool)cli["EsSocio"]!;
                decimal tasa = Parametro(c, esSocio ? "TasaSocio" : "TasaParticular");

                int id = c.Escalar<int>(@"INSERT INTO Prestamos (IdCliente, Monto, TasaMensual, PlazoMeses, Garantia, ValorGarantia,
                                                                  FiadorNombre, FiadorIdentidad, FiadorTelefono, IdUsuarioSolicita, Observacion)
                                          VALUES (@c, @m, @t, @p, @g, @vg, @fn, @fi, @ft, @u, @o);
                                          SELECT CAST(SCOPE_IDENTITY() AS INT)",
                    ("@c", p.IdCliente), ("@m", Ayudas.Redondear(p.Monto)), ("@t", tasa), ("@p", p.PlazoMeses), ("@g", garantia),
                    ("@vg", Ayudas.Redondear(p.ValorGarantia)), ("@fn", fiador), ("@fi", fiadorId), ("@ft", fiadorTel),
                    ("@u", s.IdUsuario), ("@o", Ayudas.Texto(p.Observacion)));
                Bitacora.Registrar(s, Modulo, "Solicitud registrada", $"Préstamo #{id} por {Ayudas.Lempiras(p.Monto)} a {p.PlazoMeses} meses", c);
                return id;
            });
        }

        public static List<Dictionary<string, object?>> Solicitudes(string? estado) =>
            Db.Tabla(@"SELECT p.IdPrestamo, c.Nombres + ' ' + c.Apellidos AS Cliente, c.EsSocio, p.Monto, p.TasaMensual, p.PlazoMeses,
                              p.FechaSolicitud, p.Estado, p.Garantia, p.ValorGarantia, p.FiadorNombre, p.FiadorIdentidad,
                              p.Observacion, p.FechaComite, p.FechaVistoBueno, p.FechaDesembolso
                       FROM Prestamos p JOIN Clientes c ON c.IdCliente = p.IdCliente
                       WHERE (@e IS NULL OR p.Estado = @e)
                       ORDER BY p.IdPrestamo DESC", ("@e", Ayudas.Texto(estado)));

        // ================================================================ comité
        public static void Decidir(Sesion s, int id, string? decision, bool vistoBueno, string? observacion)
        {
            Db.Transaccion(c =>
            {
                var p = c.Fila("SELECT Estado, Monto, ValorGarantia FROM Prestamos WHERE IdPrestamo = @i", ("@i", id));
                if (p == null) throw new ErrorNegocio("La solicitud no existe.");
                if ((string)p["Estado"]! != "Solicitado") throw new ErrorNegocio("Esta solicitud ya fue decidida.");

                if (decision == "Aprobar")
                {
                    if (!vistoBueno) throw new ErrorNegocio("Para aprobar debe confirmar el visto bueno de todos los socios.");
                    if (Ayudas.Dec(p["ValorGarantia"]) < Ayudas.Dec(p["Monto"])) throw new ErrorNegocio("La garantía no cubre el monto del préstamo.");
                    c.Ejecutar(@"UPDATE Prestamos SET Estado = 'Aprobado', FechaComite = CAST(SYSDATETIME() AS DATE), IdUsuarioComite = @u,
                                        FechaVistoBueno = CAST(SYSDATETIME() AS DATE), Observacion = ISNULL(@o, Observacion)
                                 WHERE IdPrestamo = @i", ("@u", s.IdUsuario), ("@o", Ayudas.Texto(observacion)), ("@i", id));
                    Bitacora.Registrar(s, Modulo, "Préstamo aprobado", $"Préstamo #{id} (comité y visto bueno de socios)", c);
                }
                else if (decision == "Rechazar")
                {
                    string motivo = Ayudas.Texto(observacion) ?? throw new ErrorNegocio("Escriba el motivo del rechazo.");
                    c.Ejecutar(@"UPDATE Prestamos SET Estado = 'Rechazado', FechaComite = CAST(SYSDATETIME() AS DATE), IdUsuarioComite = @u, Observacion = @o
                                 WHERE IdPrestamo = @i", ("@u", s.IdUsuario), ("@o", motivo), ("@i", id));
                    Bitacora.Registrar(s, Modulo, "Préstamo rechazado", $"Préstamo #{id}: {motivo}", c);
                }
                else throw new ErrorNegocio("Decisión no válida.");
            });
        }

        // ================================================================ desembolso (tesorera)
        public static void Desembolsar(Sesion s, int id)
        {
            Db.Transaccion(c =>
            {
                var p = c.Fila(@"SELECT p.Estado, p.Monto, p.PlazoMeses, cl.Nombres + ' ' + cl.Apellidos AS Cliente
                                 FROM Prestamos p JOIN Clientes cl ON cl.IdCliente = p.IdCliente WHERE p.IdPrestamo = @i", ("@i", id));
                if (p == null) throw new ErrorNegocio("El préstamo no existe.");
                if ((string)p["Estado"]! != "Aprobado") throw new ErrorNegocio("Solo se puede entregar un préstamo aprobado por el comité.");

                decimal monto = Ayudas.Dec(p["Monto"]);
                decimal saldo = CajaServicio.Saldo(c);
                if (monto > saldo) throw new ErrorNegocio($"No hay fondos suficientes en caja. Saldo: {Ayudas.Lempiras(saldo)}, préstamo: {Ayudas.Lempiras(monto)}.");

                DateTime hoy = DateTime.Today;
                c.Ejecutar(@"UPDATE Prestamos SET Estado = 'Activo', FechaDesembolso = @f, IdUsuarioDesembolsa = @u WHERE IdPrestamo = @i",
                           ("@f", hoy), ("@u", s.IdUsuario), ("@i", id));

                // El capital completo se debe al terminar el plazo (puede pagarse antes).
                int plazo = Convert.ToInt32(p["PlazoMeses"]);
                c.Ejecutar("INSERT INTO Cargos (IdPrestamo, NumeroCuota, Tipo, FechaVencimiento, Monto) VALUES (@i, @n, 'Capital', @v, @m)",
                           ("@i", id), ("@n", plazo), ("@v", hoy.AddMonths(plazo)), ("@m", monto));

                CajaServicio.Registrar(c, s, $"Préstamo #{id} entregado a {p["Cliente"]}", 0, monto, "Desembolso", id);
                Bitacora.Registrar(s, Modulo, "Préstamo desembolsado", $"Préstamo #{id} por {Ayudas.Lempiras(monto)}", c);
            });
        }

        // ================================================================ intereses y mora
        /// <summary>Genera los cargos de interés y mora que ya corresponden a hoy. Se puede llamar las veces que sea.</summary>
        public static void ActualizarCargos(Consulta c, int idPrestamo)
        {
            var p = c.Fila("SELECT Monto, TasaMensual, FechaDesembolso FROM Prestamos WHERE IdPrestamo = @i AND Estado = 'Activo'", ("@i", idPrestamo));
            if (p == null) return;

            decimal monto = Ayudas.Dec(p["Monto"]);
            decimal tasa = Ayudas.Dec(p["TasaMensual"]);
            DateTime desembolso = Convert.ToDateTime(p["FechaDesembolso"]).Date;
            decimal tasaMora = Parametro(c, "TasaMora");
            DateTime hoy = DateTime.Today;

            for (int n = 1; ; n++)
            {
                DateTime inicio = desembolso.AddMonths(n - 1);
                DateTime vence = desembolso.AddMonths(n);
                if (inicio >= hoy) break;                       // ese mes todavía no empieza

                // Interés del mes n: sobre el capital que quedaba al empezar el mes
                int hayInteres = c.Escalar<int>("SELECT COUNT(*) FROM Cargos WHERE IdPrestamo = @p AND Tipo = 'Interes' AND NumeroCuota = @n",
                                                ("@p", idPrestamo), ("@n", n));
                if (hayInteres == 0)
                {
                    decimal capitalPagado = c.Escalar<decimal>("SELECT ISNULL(SUM(MontoCapital), 0) FROM Abonos WHERE IdPrestamo = @p AND Fecha <= @f",
                                                               ("@p", idPrestamo), ("@f", inicio));
                    decimal saldoCapital = monto - capitalPagado;
                    decimal interes = Ayudas.Redondear(saldoCapital * tasa / 100m);
                    if (saldoCapital > 0 && interes > 0)
                    {
                        c.Ejecutar("INSERT INTO Cargos (IdPrestamo, NumeroCuota, Tipo, FechaVencimiento, Monto) VALUES (@p, @n, 'Interes', @v, @m)",
                                   ("@p", idPrestamo), ("@n", n), ("@v", vence), ("@m", interes));
                        hayInteres = 1;
                    }
                }

                // Mora: el mes ya venció y el interés de ese mes no se había pagado a tiempo
                if (hayInteres > 0 && vence < hoy)
                {
                    int hayMora = c.Escalar<int>("SELECT COUNT(*) FROM Cargos WHERE IdPrestamo = @p AND Tipo = 'Mora' AND NumeroCuota = @n",
                                                 ("@p", idPrestamo), ("@n", n));
                    if (hayMora == 0)
                    {
                        decimal debido = c.Escalar<decimal>("SELECT ISNULL(SUM(Monto), 0) FROM Cargos WHERE IdPrestamo = @p AND Tipo = 'Interes' AND NumeroCuota <= @n",
                                                            ("@p", idPrestamo), ("@n", n));
                        decimal pagado = c.Escalar<decimal>("SELECT ISNULL(SUM(MontoInteres), 0) FROM Abonos WHERE IdPrestamo = @p AND Fecha <= @f",
                                                            ("@p", idPrestamo), ("@f", vence));
                        decimal sinPagar = debido - pagado;
                        if (sinPagar > 0.005m)
                        {
                            decimal mora = Ayudas.Redondear(sinPagar * tasaMora / 100m);
                            if (mora > 0)
                                c.Ejecutar("INSERT INTO Cargos (IdPrestamo, NumeroCuota, Tipo, FechaVencimiento, Monto) VALUES (@p, @n, 'Mora', @v, @m)",
                                           ("@p", idPrestamo), ("@n", n), ("@v", vence), ("@m", mora));
                        }
                    }
                }
            }
        }

        public static void ActualizarTodos()
        {
            Db.Transaccion(c =>
            {
                foreach (var f in c.Tabla("SELECT IdPrestamo FROM Prestamos WHERE Estado = 'Activo'"))
                    ActualizarCargos(c, Convert.ToInt32(f["IdPrestamo"]));
            });
        }

        /// <summary>Lo que todavía debe el cliente, separado en capital, interés y mora.</summary>
        public static (decimal Capital, decimal Interes, decimal Mora) Pendientes(Consulta c, int idPrestamo)
        {
            decimal monto = c.Escalar<decimal>("SELECT Monto FROM Prestamos WHERE IdPrestamo = @i", ("@i", idPrestamo));
            var a = c.Fila(@"SELECT ISNULL(SUM(MontoCapital), 0) AS CapPag, ISNULL(SUM(MontoInteres), 0) AS IntPag, ISNULL(SUM(MontoMora), 0) AS MorPag
                             FROM Abonos WHERE IdPrestamo = @i", ("@i", idPrestamo))!;
            var g = c.Fila(@"SELECT ISNULL(SUM(CASE WHEN Tipo = 'Interes' THEN Monto END), 0) AS IntCar,
                                    ISNULL(SUM(CASE WHEN Tipo = 'Mora'    THEN Monto END), 0) AS MorCar
                             FROM Cargos WHERE IdPrestamo = @i", ("@i", idPrestamo))!;
            return (monto - Ayudas.Dec(a["CapPag"]),
                    Ayudas.Dec(g["IntCar"]) - Ayudas.Dec(a["IntPag"]),
                    Ayudas.Dec(g["MorCar"]) - Ayudas.Dec(a["MorPag"]));
        }

        // ================================================================ abonos
        public static object RegistrarAbono(Sesion s, int idPrestamo, decimal monto, string? comprobante)
        {
            if (monto <= 0) throw new ErrorNegocio("El monto del pago debe ser mayor que cero.");
            monto = Ayudas.Redondear(monto);
            string? comp = Ayudas.Texto(comprobante);
            if (comp != null && comp.Length > 30) throw new ErrorNegocio("El comprobante es muy largo (máximo 30 letras).");

            return Db.Transaccion(c =>
            {
                var pr = c.Fila(@"SELECT p.Estado, cl.Nombres + ' ' + cl.Apellidos AS Cliente
                                  FROM Prestamos p JOIN Clientes cl ON cl.IdCliente = p.IdCliente WHERE p.IdPrestamo = @i", ("@i", idPrestamo));
                if (pr == null) throw new ErrorNegocio("El préstamo no existe.");
                if ((string)pr["Estado"]! != "Activo") throw new ErrorNegocio("Este préstamo no está activo (ya fue pagado o todavía no se entrega).");

                ActualizarCargos(c, idPrestamo);
                var (capital, interes, mora) = Pendientes(c, idPrestamo);
                decimal total = capital + interes + mora;
                if (monto > total + 0.005m) throw new ErrorNegocio($"El pago ({Ayudas.Lempiras(monto)}) es mayor que lo que debe ({Ayudas.Lempiras(total)}).");

                // Orden: mora, interés y lo que sobra a capital
                decimal aMora = Math.Min(monto, mora);
                decimal resto = monto - aMora;
                decimal aInteres = Math.Min(resto, interes);
                decimal aCapital = resto - aInteres;

                int idAbono = c.Escalar<int>(@"INSERT INTO Abonos (IdPrestamo, MontoCapital, MontoInteres, MontoMora, Comprobante, IdUsuario)
                                               VALUES (@p, @c, @i, @m, @k, @u);
                                               SELECT CAST(SCOPE_IDENTITY() AS INT)",
                                             ("@p", idPrestamo), ("@c", aCapital), ("@i", aInteres), ("@m", aMora), ("@k", comp), ("@u", s.IdUsuario));

                CajaServicio.Registrar(c, s, $"Pago del préstamo #{idPrestamo} – {pr["Cliente"]}", monto, 0, "Abono", idAbono);

                decimal capitalQueda = capital - aCapital;
                bool pagado = capitalQueda <= 0.005m && (interes - aInteres) <= 0.005m && (mora - aMora) <= 0.005m;
                if (pagado) c.Ejecutar("UPDATE Prestamos SET Estado = 'Pagado' WHERE IdPrestamo = @i", ("@i", idPrestamo));

                Bitacora.Registrar(s, Modulo, "Pago registrado", $"Préstamo #{idPrestamo}: {Ayudas.Lempiras(monto)} (mora {Ayudas.Lempiras(aMora)}, interés {Ayudas.Lempiras(aInteres)}, capital {Ayudas.Lempiras(aCapital)})", c);
                return new { idAbono, mora = aMora, interes = aInteres, capital = aCapital, capitalQueda, pagado };
            });
        }

        // ================================================================ consultas
        public static List<Dictionary<string, object?>> Activos()
        {
            ActualizarTodos();
            var c = Db.Directa();
            var filas = c.Tabla(@"SELECT IdPrestamo, Cliente, EsSocio, Monto, TasaMensual, SaldoCapital, Saldo, Vencido
                                  FROM vw_SituacionPrestamo WHERE Estado = 'Activo' ORDER BY Cliente");
            foreach (var f in filas)
            {
                var (capital, interes, mora) = Pendientes(c, Convert.ToInt32(f["IdPrestamo"]));
                f["InteresPendiente"] = interes;
                f["MoraPendiente"] = mora;
                f["TotalPendiente"] = capital + interes + mora;
            }
            return filas;
        }

        public static List<Dictionary<string, object?>> Situacion()
        {
            ActualizarTodos();
            return Db.Tabla(@"SELECT IdPrestamo, Cliente, EsSocio, Monto, SaldoCapital, Cargado, Abonado, Saldo, Vencido, Estado
                              FROM vw_SituacionPrestamo ORDER BY Cliente");
        }

        public static List<Dictionary<string, object?>> PrestamosDeCliente(int idCliente)
        {
            ActualizarTodos();
            return Db.Tabla(@"SELECT IdPrestamo, Monto, TasaMensual, PlazoMeses, Estado, FechaSolicitud, FechaDesembolso
                              FROM Prestamos WHERE IdCliente = @c ORDER BY IdPrestamo DESC", ("@c", idCliente));
        }

        public static object DetallePrestamo(int id)
        {
            ActualizarTodos();
            var c = Db.Directa();
            var cabecera = c.Fila(@"SELECT p.IdPrestamo, cl.Nombres + ' ' + cl.Apellidos AS Cliente, cl.EsSocio, p.Monto, p.TasaMensual, p.PlazoMeses,
                                           p.Estado, p.FechaDesembolso, p.Garantia, p.ValorGarantia, p.FiadorNombre, p.FiadorIdentidad
                                    FROM Prestamos p JOIN Clientes cl ON cl.IdCliente = p.IdCliente WHERE p.IdPrestamo = @i", ("@i", id));
            if (cabecera == null) throw new ErrorNegocio("El préstamo no existe.");
            var (capital, interes, mora) = Pendientes(c, id);
            return new
            {
                prestamo = cabecera,
                cargos = c.Tabla("SELECT NumeroCuota, Tipo, FechaVencimiento, Monto FROM Cargos WHERE IdPrestamo = @i ORDER BY FechaVencimiento, Tipo", ("@i", id)),
                abonos = c.Tabla("SELECT Fecha, MontoCapital, MontoInteres, MontoMora, Monto, Comprobante FROM Abonos WHERE IdPrestamo = @i ORDER BY IdAbono", ("@i", id)),
                pendiente = new { capital, interes, mora, total = capital + interes + mora }
            };
        }
    }
}
