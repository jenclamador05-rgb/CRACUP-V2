using System;
using CajaRuralV2.Datos;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    public static class AutenticacionServicio
    {
        private const int MaxIntentos = 3;
        private const int MinutosBloqueo = 15;

        /// <summary>
        /// Si no hay ningún usuario, crea uno por cada rol para la primera puesta en marcha.
        /// Las claves iniciales están en LEEME.md; cada persona debe cambiar la suya en Usuarios.
        /// </summary>
        public static void CrearUsuarioInicial()
        {
            if (Db.Escalar<int>("SELECT COUNT(*) FROM Usuarios") > 0) return;
            var iniciales = new (string Usuario, string Nombre, string Rol, string Clave)[]
            {
                ("presidente",     "Presidente de CRACUP",     Rol.Presidente,     "Presi2026*"),
                ("vicepresidente", "Vicepresidente de CRACUP", Rol.Vicepresidente, "Vice2026*"),
                ("secretaria",     "Secretaria de CRACUP",     Rol.Secretaria,     "Secre2026*"),
                ("tesorera",       "Tesorera de CRACUP",       Rol.Tesorera,       "Tesor2026*"),
                ("comite",         "Comité de crédito",        Rol.Comite,         "Comite2026*")
            };
            foreach (var u in iniciales)
                Db.Ejecutar(@"INSERT INTO Usuarios (IdRol, NombreUsuario, NombreCompleto, ClaveHash)
                              VALUES ((SELECT IdRol FROM Roles WHERE Nombre = @r), @u, @n, @h)",
                            ("@r", u.Rol), ("@u", u.Usuario), ("@n", u.Nombre), ("@h", Seguridad.Hashear(u.Clave)));
        }

        public static Sesion Entrar(string usuario, string clave, string rolElegido)
        {
            if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(clave) || string.IsNullOrWhiteSpace(rolElegido))
                throw new ErrorNegocio("Elija un rol y complete usuario y contraseña.");

            var u = Db.Fila(@"SELECT u.IdUsuario, u.NombreUsuario, u.NombreCompleto, u.ClaveHash, u.Activo,
                                     u.IntentosFallidos, u.BloqueadoHasta, r.Nombre AS Rol
                              FROM Usuarios u JOIN Roles r ON r.IdRol = u.IdRol
                              WHERE u.NombreUsuario = @u", ("@u", usuario.Trim()));

            // Mismo mensaje si el usuario no existe o la clave falla: no se revela cuál de los dos
            const string generico = "Usuario o contraseña incorrectos.";
            if (u == null)
            {
                Bitacora.Registrar(null, "Sistema", "Login fallido", "Usuario inexistente: " + usuario.Trim());
                throw new ErrorNegocio(generico, 401);
            }

            int id = Convert.ToInt32(u["IdUsuario"]);
            var bloqueado = u["BloqueadoHasta"] as DateTime?;
            if (bloqueado != null && bloqueado > DateTime.Now)
                throw new ErrorNegocio($"Usuario bloqueado hasta las {bloqueado:HH:mm}. Intente más tarde.", 423);

            if (!(bool)u["Activo"])
                throw new ErrorNegocio("Este usuario está desactivado.", 403);

            if (!Seguridad.Verificar(clave, (string)u["ClaveHash"]!))
            {
                int intentos = Convert.ToInt32(u["IntentosFallidos"]) + 1;
                if (intentos >= MaxIntentos)
                {
                    Db.Ejecutar("UPDATE Usuarios SET IntentosFallidos = 0, BloqueadoHasta = DATEADD(MINUTE, @m, SYSDATETIME()) WHERE IdUsuario = @i",
                                ("@m", MinutosBloqueo), ("@i", id));
                    Bitacora.Registrar(null, "Sistema", "Usuario bloqueado", usuario.Trim());
                    throw new ErrorNegocio($"Demasiados intentos. Usuario bloqueado {MinutosBloqueo} minutos.", 423);
                }
                Db.Ejecutar("UPDATE Usuarios SET IntentosFallidos = @n WHERE IdUsuario = @i", ("@n", intentos), ("@i", id));
                Bitacora.Registrar(null, "Sistema", "Login fallido", usuario.Trim());
                throw new ErrorNegocio(generico + $" Intentos restantes: {MaxIntentos - intentos}.", 401);
            }

            // La clave es correcta; ahora se comprueba que el rol elegido sea el del usuario
            string rolReal = (string)u["Rol"]!;
            if (!string.Equals(rolReal, rolElegido, StringComparison.Ordinal))
                throw new ErrorNegocio($"Este usuario no tiene el rol \"{rolElegido}\". Elija el rol correcto.", 403);

            Db.Ejecutar("UPDATE Usuarios SET IntentosFallidos = 0, BloqueadoHasta = NULL WHERE IdUsuario = @i", ("@i", id));
            var sesion = Sesiones.Crear(id, (string)u["NombreUsuario"]!, (string)u["NombreCompleto"]!, (string)u["Rol"]!);
            Bitacora.Registrar(sesion, "Sistema", "Inicio de sesión");
            return sesion;
        }
    }
}
