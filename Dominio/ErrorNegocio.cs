using System;

namespace CajaRuralV2.Dominio
{
    /// <summary>
    /// Error que SÍ se le muestra al usuario ("Ya hay una jornada abierta").
    /// Cualquier otra excepción se considera un fallo del programa y solo se muestra un mensaje genérico.
    /// </summary>
    public class ErrorNegocio : Exception
    {
        public int Codigo { get; }
        public ErrorNegocio(string mensaje, int codigo = 400) : base(mensaje) { Codigo = codigo; }
    }
}
