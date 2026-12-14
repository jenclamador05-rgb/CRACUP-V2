using CajaRuralV2.Dominio;
using CajaRuralV2.Servicios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CajaRuralV2.Api
{
    public record EstadoPeticion(bool Activo);

    /// <summary>CICLO 3 – CONTROL: clientes y socios, aportaciones, libro de caja, reportes, panel, usuarios y bitácora.</summary>
    public class ApiControl : IApiModulo
    {
        public string Nombre => "control";

        public Tarea[] Tareas() => new[]
        {
            new Tarea("Control", "Panel de control",        "Indicadores y gráficos de la caja.",           "/control/panel.html",         Permisos.Gestion, Permisos.Nadie),
            new Tarea("Control", "Socios y clientes",       "Registrar socios y particulares.",             "/control/clientes.html",      Permisos.Todos, Permisos.Control),
            new Tarea("Control", "Aportaciones y ahorros",  "Aportación mensual y ahorros de cada socio.",  "/control/aportaciones.html",  Permisos.Gestion, Permisos.Gestion),
            new Tarea("Control", "Libro de caja",           "Todas las entradas y salidas de dinero.",      "/control/libro-caja.html",    Permisos.Gestion, Permisos.Gestion),
            new Tarea("Control", "Reportes",                "Ventas, cartera y aportaciones.",              "/control/reportes.html",      Permisos.Gestion, Permisos.Nadie),
            new Tarea("Control", "Usuarios",                "Crear usuarios y asignar roles.",              "/control/usuarios.html",      Permisos.Administracion, Permisos.Administracion),
            new Tarea("Control", "Bitácora",                "Quién hizo qué y cuándo.",                     "/control/bitacora.html",      Permisos.Administracion, Permisos.Nadie),
        };

        public void Mapear(RouteGroupBuilder g)
        {
            // Clientes y socios
            g.MapGet("/clientes", (string? buscar) => Results.Ok(ControlServicio.Clientes(buscar))).Roles(Permisos.Todos);
            g.MapPost("/clientes", (HttpContext ctx, ClientePeticion p) =>
                Results.Ok(new { idCliente = ControlServicio.GuardarCliente(ctx.Quien(), p) })).Roles(Permisos.Control);
            g.MapPost("/clientes/{id:int}/estado", (int id, HttpContext ctx, EstadoPeticion p) =>
            {
                ControlServicio.CambiarEstadoCliente(ctx.Quien(), id, p.Activo);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Control);

            // Aportaciones y ahorros
            g.MapGet("/aportes", () => Results.Ok(ControlServicio.Aportes())).Roles(Permisos.Gestion);
            g.MapGet("/saldos-socios", () => Results.Ok(ControlServicio.SaldosSocios())).Roles(Permisos.Gestion);
            g.MapPost("/aportes", (HttpContext ctx, AportePeticion p) =>
            {
                ControlServicio.RegistrarAporte(ctx.Quien(), p);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Gestion);

            // Libro de caja
            g.MapGet("/libro-caja", (string? desde, string? hasta, string? origen) => Results.Ok(ControlServicio.LibroCaja(desde, hasta, origen))).Roles(Permisos.Gestion);
            g.MapPost("/libro-caja/movimiento", (HttpContext ctx, MovimientoPeticion p) =>
            {
                ControlServicio.MovimientoManual(ctx.Quien(), p);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Gestion);

            // Reportes y panel
            g.MapGet("/reportes/ventas", (string? desde, string? hasta) => Results.Ok(ControlServicio.ReporteVentas(desde, hasta))).Roles(Permisos.Gestion);
            g.MapGet("/reportes/cartera", () => Results.Ok(ControlServicio.ReporteCartera())).Roles(Permisos.Gestion);
            g.MapGet("/reportes/aportaciones", () => Results.Ok(ControlServicio.ReporteAportaciones())).Roles(Permisos.Gestion);
            g.MapGet("/panel", () => Results.Ok(ControlServicio.Panel())).Roles(Permisos.Gestion);

            // Usuarios (solo Presidente y Vicepresidente)
            g.MapGet("/roles", () => Results.Ok(ControlServicio.Roles())).Roles(Permisos.Administracion);
            g.MapGet("/usuarios", () => Results.Ok(ControlServicio.Usuarios())).Roles(Permisos.Administracion);
            g.MapPost("/usuarios", (HttpContext ctx, UsuarioPeticion p) =>
            {
                ControlServicio.GuardarUsuario(ctx.Quien(), p);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Administracion);
            g.MapPost("/usuarios/{id:int}/estado", (int id, HttpContext ctx, EstadoPeticion p) =>
            {
                ControlServicio.CambiarEstadoUsuario(ctx.Quien(), id, p.Activo);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Administracion);

            // Bitácora
            g.MapGet("/bitacora", (string? desde, string? hasta, string? usuario, string? modulo) =>
                Results.Ok(ControlServicio.ListarBitacora(desde, hasta, usuario, modulo))).Roles(Permisos.Administracion);
        }
    }
}
