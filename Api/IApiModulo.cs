using System;
using System.Linq;
using CajaRuralV2.Dominio;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CajaRuralV2.Api
{
    /// <summary>Una "tarea" que aparece como tarjeta en la pantalla de inicio.</summary>
    /// <summary>
    /// Roles = quién ve la tarjeta. Editan = quién puede CAMBIAR datos ahí (los demás solo ven).
    /// </summary>
    public record Tarea(string Ciclo, string Titulo, string Descripcion, string Ruta, string[] Roles, string[] Editan);

    /// <summary>
    /// Cada ciclo (Recaudación, Crédito, Control) es una clase que implementa esto.
    /// El servidor las encuentra solas: basta con crear la clase, no hay que registrarla en ningún lado.
    /// </summary>
    public interface IApiModulo
    {
        /// <summary>Parte de la dirección: "recaudacion" -> /api/recaudacion/...</summary>
        string Nombre { get; }

        /// <summary>Tarjetas que este ciclo muestra en el inicio (se filtran por rol).</summary>
        Tarea[] Tareas();

        /// <summary>Define los endpoints del ciclo.</summary>
        void Mapear(RouteGroupBuilder g);
    }

    public static class Permisos
    {
        /// <summary>Presidente y Vicepresidente: supervisan, ven todo y administran usuarios.</summary>
        public static readonly string[] Administracion = { Rol.Presidente, Rol.Vicepresidente };
        /// <summary>Quienes llevan el control: Administración + Secretaria (socios, solicitudes).</summary>
        public static readonly string[] Control = { Rol.Presidente, Rol.Vicepresidente, Rol.Secretaria };
        /// <summary>Área administrativa y financiera: Control + Tesorera (ventas, caja, abonos).</summary>
        public static readonly string[] Gestion = { Rol.Presidente, Rol.Vicepresidente, Rol.Secretaria, Rol.Tesorera };
        /// <summary>Solo el comité de crédito aprueba o rechaza préstamos.</summary>
        public static readonly string[] Comite = { Rol.Comite };
        /// <summary>Solo la tesorera entrega el dinero de un préstamo.</summary>
        public static readonly string[] Tesoreria = { Rol.Tesorera };
        /// <summary>Todos los roles (solo ver).</summary>
        public static readonly string[] Todos = { Rol.Presidente, Rol.Vicepresidente, Rol.Secretaria, Rol.Tesorera, Rol.Comite };
        public static readonly string[] Nadie = new string[0];

        /// <summary>Solo deja pasar a los roles indicados. Uso: g.MapPost("/x", ...).Roles(Permisos.Gestion);</summary>
        public static TBuilder Roles<TBuilder>(this TBuilder b, params string[] roles) where TBuilder : IEndpointConventionBuilder
        {
            b.AddEndpointFilter(async (ctx, next) =>
            {
                var s = ctx.HttpContext.Items["sesion"] as Sesion;
                if (s == null) throw new ErrorNegocio("Debe iniciar sesión.", 401);
                if (!roles.Contains(s.Rol)) throw new ErrorNegocio("Su rol no tiene permiso para esta operación.", 403);
                return await next(ctx);
            });
            return b;
        }

        /// <summary>Quién está haciendo la petición.</summary>
        public static Sesion Quien(this HttpContext ctx) =>
            ctx.Items["sesion"] as Sesion ?? throw new ErrorNegocio("Debe iniciar sesión.", 401);
    }
}
