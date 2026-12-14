using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CajaRuralV2.Dominio
{
    /// <summary>Roles del sistema (los mismos nombres que la tabla Roles).</summary>
    public static class Rol
    {
        public const string Presidente     = "Presidente";
        public const string Vicepresidente = "Vicepresidente";
        public const string Secretaria     = "Secretaria";   // lleva el control y ayuda a llenar solicitudes
        public const string Tesorera       = "Tesorera";     // entrega el dinero y lo anota
        public const string Comite         = "Comité";       // comité de crédito: aprueba préstamos
    }

    /// <summary>Quién está dentro del sistema. Vive en memoria mientras el programa esté abierto.</summary>
    public class Sesion
    {
        public string Id { get; init; } = "";
        public int IdUsuario { get; init; }
        public string Usuario { get; init; } = "";
        public string Nombre { get; init; } = "";
        public string Rol { get; init; } = "";
    }

    public static class Sesiones
    {
        private static readonly ConcurrentDictionary<string, Sesion> _activas = new();

        public static Sesion Crear(int idUsuario, string usuario, string nombre, string rol)
        {
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var s = new Sesion { Id = id, IdUsuario = idUsuario, Usuario = usuario, Nombre = nombre, Rol = rol };
            _activas[id] = s;
            return s;
        }

        public static Sesion? Buscar(string? id) =>
            id != null && _activas.TryGetValue(id, out var s) ? s : null;

        public static void Cerrar(string? id)
        {
            if (id != null) _activas.TryRemove(id, out _);
        }
    }
}
