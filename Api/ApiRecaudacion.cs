using System.Collections.Generic;
using CajaRuralV2.Dominio;
using CajaRuralV2.Servicios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CajaRuralV2.Api
{
    public record AbrirPeticion(string? Fecha, string? Descripcion);
    public record TicketPeticion(string? Cliente, List<LineaTicket>? Lineas);
    public record MotivoPeticion(string? Motivo);
    public record GastoPeticion(string? Concepto, decimal Monto);

    /// <summary>CICLO 1 – RECAUDACIÓN: jornada -> tickets -> gastos -> cierre. La lógica está en RecaudacionServicio.</summary>
    public class ApiRecaudacion : IApiModulo
    {
        public string Nombre => "recaudacion";

        public Tarea[] Tareas() => new[]
        {
            new Tarea("Recaudación", "Jornada de venta",     "Abrir el día, anotar gastos y cerrar: la ganancia entra a caja.", "/recaudacion/jornada.html",   Permisos.Gestion, Permisos.Gestion),
            new Tarea("Recaudación", "Registrar ticket",     "Anotar cada venta, ticket por ticket.",                            "/recaudacion/ticket.html",    Permisos.Gestion, Permisos.Gestion),
            new Tarea("Recaudación", "Historial de jornadas","Ventas, gastos y ganancia de jornadas anteriores.",               "/recaudacion/historial.html", Permisos.Gestion, Permisos.Nadie),
        };

        public void Mapear(RouteGroupBuilder g)
        {
            g.MapGet("/productos", () => Results.Ok(RecaudacionServicio.Productos())).Roles(Permisos.Gestion);
            g.MapGet("/jornada-actual", () => Results.Ok(RecaudacionServicio.JornadaActual())).Roles(Permisos.Gestion);
            g.MapGet("/jornadas", () => Results.Ok(RecaudacionServicio.Historial())).Roles(Permisos.Gestion);

            g.MapPost("/jornadas/abrir", (HttpContext ctx, AbrirPeticion p) =>
                Results.Ok(new { idJornada = RecaudacionServicio.Abrir(ctx.Quien(), p.Fecha, p.Descripcion) })).Roles(Permisos.Gestion);
            g.MapPost("/jornadas/cerrar", (HttpContext ctx) => Results.Ok(RecaudacionServicio.Cerrar(ctx.Quien()))).Roles(Permisos.Gestion);

            g.MapGet("/tickets", (int? idJornada) => Results.Ok(RecaudacionServicio.Tickets(idJornada))).Roles(Permisos.Gestion);
            g.MapPost("/tickets", (HttpContext ctx, TicketPeticion p) =>
                Results.Ok(RecaudacionServicio.CrearTicket(ctx.Quien(), p.Cliente, p.Lineas))).Roles(Permisos.Gestion);
            g.MapPost("/tickets/{id:int}/anular", (int id, HttpContext ctx, MotivoPeticion p) =>
            {
                RecaudacionServicio.AnularTicket(ctx.Quien(), id, p.Motivo);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Gestion);

            g.MapGet("/gastos", () => Results.Ok(RecaudacionServicio.Gastos())).Roles(Permisos.Gestion);
            g.MapPost("/gastos", (HttpContext ctx, GastoPeticion p) =>
            {
                RecaudacionServicio.AgregarGasto(ctx.Quien(), p.Concepto, p.Monto);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Gestion);
            g.MapPost("/gastos/{id:int}/eliminar", (int id, HttpContext ctx) =>
            {
                RecaudacionServicio.EliminarGasto(ctx.Quien(), id);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Gestion);
        }
    }
}
