using System;
using System.Security.Cryptography;

namespace CajaRuralV2.Servicios
{
    /// <summary>Contraseñas: nunca se guardan tal cual, solo su "hash" (PBKDF2 + sal aleatoria).</summary>
    public static class Seguridad
    {
        private const int Iteraciones = 100_000;

        /// <summary>Devuelve "iteraciones.sal.hash" (todo en Base64).</summary>
        public static string Hashear(string clave)
        {
            byte[] sal = RandomNumberGenerator.GetBytes(16);
            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
            return $"{Iteraciones}.{Convert.ToBase64String(sal)}.{Convert.ToBase64String(hash)}";
        }

        public static bool Verificar(string clave, string guardado)
        {
            try
            {
                var partes = guardado.Split('.');
                if (partes.Length != 3) return false;
                int it = int.Parse(partes[0]);
                byte[] sal = Convert.FromBase64String(partes[1]);
                byte[] esperado = Convert.FromBase64String(partes[2]);
                byte[] calculado = Rfc2898DeriveBytes.Pbkdf2(clave, sal, it, HashAlgorithmName.SHA256, esperado.Length);
                return CryptographicOperations.FixedTimeEquals(calculado, esperado);
            }
            catch
            {
                return false;
            }
        }
    }
}
