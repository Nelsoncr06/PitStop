using System;

namespace PitStop.Entidades.DTOs.Autenticacion
{
    // Respuesta de transporte. No representa una tabla.
    public sealed class TokenAcceso
    {
        public string Token { get; init; } = string.Empty;

        public string Tipo => "Bearer";

        public DateTime FechaExpiracionUtc { get; init; }
    }
}

