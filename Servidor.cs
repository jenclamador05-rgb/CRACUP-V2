using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CajaRuralV2.Api;
using CajaRuralV2.Dominio;
using CajaRuralV2.Servicios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CajaRuralV2
{
    /// <summary>
    /// Servidor local: escucha SOLO en 127.0.0.1 (esta computadora) y en un puerto libre al azar.
    /// Sirve las pantallas (wwwroot) y la API (/api/...).
    /// </summary>
    public static class Servidor
    {
        public const string CookieSesion = "sid";
        private static WebApplication? _app;

        public static string Iniciar()
        {
            AutenticacionServicio.CrearUsuarioInicial();      // falla aquí si no hay base de datos

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
                WebRootPath = "wwwroot"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();

            var app = builder.Build();

            // 1) Manejo de errores y sesión
            app.Use(async (ctx, next) =>
            {
                try
                {
                    string ruta = ctx.Request.Path.Value ?? "";
                    if (ruta.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
                    {
                        var sesion = Sesiones.Buscar(ctx.Request.Cookies[CookieSesion]);
                        ctx.Items["sesion"] = sesion;
                        bool publica = ruta.Equals("/api/sistema/login", StringComparison.OrdinalIgnoreCase);
                        if (sesion == null && !publica) throw new ErrorNegocio("Debe iniciar sesión.", 401);
                    }
                    await next();
                }
                catch (ErrorNegocio ex)
                {
                    ctx.Response.StatusCode = ex.Codigo;
                    await ctx.Response.WriteAsJsonAsync(new { mensaje = ex.Message });
                }
                catch (Exception)
                {
                    ctx.Response.StatusCode = 500;
                    await ctx.Response.WriteAsJsonAsync(new { mensaje = "Ocurrió un error inesperado. Intente de nuevo." });
                }
            });

            // 2) Pantallas
            app.MapGet("/", (HttpContext c) => { c.Response.Redirect("/login.html"); return Task.CompletedTask; });
            app.UseStaticFiles();

            // 3) API: cada clase IApiModulo se encuentra sola
            var api = app.MapGroup("/api");
            foreach (var m in Modulos())
                m.Mapear(api.MapGroup("/" + m.Nombre));

            app.Start();
            _app = app;
            string url = app.Urls.First();
            return url.EndsWith("/") ? url : url + "/";
        }

        public static void Detener()
        {
            _app?.StopAsync().GetAwaiter().GetResult();
        }

        /// <summary>Todos los ciclos del sistema (clases que implementan IApiModulo).</summary>
        public static List<IApiModulo> Modulos() =>
            Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => typeof(IApiModulo).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
                .Select(t => (IApiModulo)Activator.CreateInstance(t)!)
                .OrderBy(m => m.Nombre)
                .ToList();
    }
}
