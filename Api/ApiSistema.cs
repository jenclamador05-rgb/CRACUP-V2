using System;
using System.Linq;
using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;
using CajaRuralV2.Servicios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CajaRuralV2.Api
{
    /// <summary>Sesión e inicio. Es común a todo el equipo: no se edita sin avisar.</summary>
    public class ApiSistema : IApiModulo
    {
        public string Nombre => "sistema";
        public Tarea[] Tareas() => new Tarea[0];

        public void Mapear(RouteGroupBuilder g)
        {
            // Entrar
            g.MapPost("/login", (HttpContext ctx, LoginPeticion p) =>
            {
                var s = AutenticacionServicio.Entrar(p.Usuario ?? "", p.Clave ?? "", p.Rol ?? "");
                ctx.Response.Cookies.Append(Servidor.CookieSesion, s.Id, new CookieOptions
                {
                    HttpOnly = true,                       // JavaScript no puede leer la cookie
                    SameSite = SameSiteMode.Strict,
                    Path = "/"
                });
                return Results.Ok(new { s.Usuario, s.Nombre, s.Rol });
            });

            // Salir
            g.MapPost("/logout", (HttpContext ctx) =>
            {
                var s = ctx.Quien();
                Bitacora.Registrar(s, "Sistema", "Cierre de sesión");
                Sesiones.Cerrar(s.Id);
                ctx.Response.Cookies.Delete(Servidor.CookieSesion);
                return Results.Ok(new { ok = true });
            });

            // ¿Quién soy?
            g.MapGet("/yo", (HttpContext ctx) =>
            {
                var s = ctx.Quien();
                return Results.Ok(new { s.Usuario, s.Nombre, s.Rol });
            });

            // Tarjetas del inicio, ya filtradas por rol y agrupadas por ciclo
            g.MapGet("/tareas", (HttpContext ctx) =>
            {
                var s = ctx.Quien();
                var orden = new[] { "recaudacion", "credito", "control" };
                var tareas = Servidor.Modulos()
                    .OrderBy(m => Array.IndexOf(orden, m.Nombre))
                    .SelectMany(m => m.Tareas())
                    .Where(t => t.Roles.Contains(s.Rol))
                    .Select(t => new { ciclo = t.Ciclo, titulo = t.Titulo, descripcion = t.Descripcion, ruta = t.Ruta, soloLectura = !t.Editan.Contains(s.Rol) });
                return Results.Ok(tareas);
            });

            // Resumen de la parte superior del inicio
            g.MapGet("/estado", () =>
            {
                var jornada = Db.Fila("SELECT IdJornada, Fecha, Descripcion, Tickets, Total FROM vw_TotalJornada WHERE Estado = 'Abierta'");
                return Results.Ok(new
                {
                    saldoCaja = Db.Escalar<decimal>("SELECT Saldo FROM vw_SaldoCaja"),
                    prestamosActivos = Db.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE Estado = 'Activo'"),
                    solicitudesPendientes = Db.Escalar<int>("SELECT COUNT(*) FROM Prestamos WHERE Estado = 'Solicitado'"),
                    jornada
                });
            }).Roles(Permisos.Gestion);
        }
    }

    public record LoginPeticion(string? Usuario, string? Clave, string? Rol);
}
