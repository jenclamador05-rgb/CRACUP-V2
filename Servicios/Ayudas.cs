using System;
using System.Globalization;
using System.Text.RegularExpressions;
using CajaRuralV2.Dominio;

namespace CajaRuralV2.Servicios
{
    /// <summary>Validaciones y conversiones comunes a todos los servicios.</summary>
    public static class Ayudas
    {
        private static readonly Regex _identidad = new(@"^\d{4}-\d{4}-\d{5}$");
        private static readonly Regex _telefono = new(@"^[0-9\- ]{8,15}$");

        /// <summary>Texto limpio, o null si está vacío.</summary>
        public static string? Texto(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

        /// <summary>Fecha en formato aaaa-mm-dd (como la envía la pantalla), o null.</summary>
        public static DateTime? Fecha(string? t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            if (DateTime.TryParseExact(t.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
                return f.Date;
            throw new ErrorNegocio("Fecha no válida. Use el formato aaaa-mm-dd.");
        }

        public static decimal Redondear(decimal d) => Math.Round(d, 2, MidpointRounding.AwayFromZero);

        public static decimal Dec(object? v) => v == null ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);

        public static void ExigirIdentidad(string? identidad, string quien)
        {
            if (identidad == null || !_identidad.IsMatch(identidad))
                throw new ErrorNegocio($"La identidad de {quien} debe tener el formato 0000-0000-00000.");
        }

        public static void ValidarTelefono(string? telefono)
        {
            if (telefono != null && !_telefono.IsMatch(telefono))
                throw new ErrorNegocio("El teléfono solo puede llevar números y guiones (mínimo 8 dígitos).");
        }

        public static string Lempiras(decimal d) => "L. " + d.ToString("N2", CultureInfo.InvariantCulture);
    }
}
