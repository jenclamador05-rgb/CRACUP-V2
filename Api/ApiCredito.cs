using CajaRuralV2.Dominio;
using CajaRuralV2.Servicios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CajaRuralV2.Api
{
    public record DecisionPeticion(string? Decision, bool VistoBueno, string? Observacion);
    public record AbonoPeticion(int IdPrestamo, decimal Monto, string? Comprobante);

    /// <summary>
    /// CICLO 2 – CRÉDITO: solicitar -> aprobar (comité + socios) -> desembolsar (tesorera) -> abonar -> estado de cuenta.
    /// Reglas: el monto no puede superar el saldo de caja; la garantía debe valer lo prestado; 3 % socio / 4 % particular
    /// sobre el saldo de capital; mora 3 %. La lógica está en CreditoServicio.
    /// </summary>
    public class ApiCredito : IApiModulo
    {
        public string Nombre => "credito";

        public Tarea[] Tareas() => new[]
        {
            new Tarea("Crédito", "Solicitar préstamo",         "La Secretaria ayuda al cliente a llenar la solicitud.", "/credito/solicitar.html",     Permisos.Todos, Permisos.Control),
            new Tarea("Crédito", "Aprobar préstamo",           "Comité de crédito y visto bueno de los socios.",        "/credito/aprobar.html",       Permisos.Todos, Permisos.Comite),
            new Tarea("Crédito", "Desembolsar préstamo",       "La Tesorera entrega el dinero y lo anota.",             "/credito/desembolsar.html",   Permisos.Todos, Permisos.Tesoreria),
            new Tarea("Crédito", "Registrar pago",             "Pago del cliente: mora, interés y capital.",            "/credito/abono.html",         Permisos.Gestion, Permisos.Gestion),
            new Tarea("Crédito", "Estado de cuenta",           "Qué debe, qué ha pagado y qué está vencido.",           "/credito/estado-cuenta.html", Permisos.Todos, Permisos.Nadie),
        };

        public void Mapear(RouteGroupBuilder g)
        {
            g.MapGet("/tasas", () => Results.Ok(CreditoServicio.Tasas())).Roles(Permisos.Todos);
            g.MapPost("/solicitudes", (HttpContext ctx, SolicitudPeticion p) =>
                Results.Ok(new { idPrestamo = CreditoServicio.Solicitar(ctx.Quien(), p) })).Roles(Permisos.Control);
            g.MapGet("/solicitudes", (string? estado) => Results.Ok(CreditoServicio.Solicitudes(estado))).Roles(Permisos.Todos);

            g.MapPost("/solicitudes/{id:int}/decidir", (int id, HttpContext ctx, DecisionPeticion p) =>
            {
                CreditoServicio.Decidir(ctx.Quien(), id, p.Decision, p.VistoBueno, p.Observacion);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Comite);

            g.MapPost("/prestamos/{id:int}/desembolsar", (int id, HttpContext ctx) =>
            {
                CreditoServicio.Desembolsar(ctx.Quien(), id);
                return Results.Ok(new { ok = true });
            }).Roles(Permisos.Tesoreria);

            g.MapGet("/activos", () => Results.Ok(CreditoServicio.Activos())).Roles(Permisos.Gestion);
            g.MapPost("/abonos", (HttpContext ctx, AbonoPeticion p) =>
                Results.Ok(CreditoServicio.RegistrarAbono(ctx.Quien(), p.IdPrestamo, p.Monto, p.Comprobante))).Roles(Permisos.Gestion);

            g.MapGet("/situacion", () => Results.Ok(CreditoServicio.Situacion())).Roles(Permisos.Todos);
            g.MapGet("/cliente/{id:int}/prestamos", (int id) => Results.Ok(CreditoServicio.PrestamosDeCliente(id))).Roles(Permisos.Todos);
            g.MapGet("/prestamo/{id:int}", (int id) => Results.Ok(CreditoServicio.DetallePrestamo(id))).Roles(Permisos.Todos);
        }
    }
}
