using System;

namespace PitStop.Entidades.Modelos
{
    /// <summary>
    /// Persistencia técnica de sesiones: decisión D6 del plan de desarrollo.
    /// Permite implementar RF-01 (cierre efectivo) y RN-17 (inactividad).
    /// No sustituye a Usuario ni almacena contraseñas o tokens JWT.
    /// Todas las fechas se registrarán en UTC desde el servicio.
    /// </summary>
    public class SesionUsuario
    {
        // El servicio generará un Guid nuevo al iniciar una sesión.
        public Guid Id { get; set; }

        public int UsuarioId { get; set; }

        public DateTime FechaCreacionUtc { get; set; }

        public DateTime UltimaActividadUtc { get; set; }

        // NULL significa que no se ha revocado explícitamente.
        // Una sesión también puede ser inválida por inactividad.
        public DateTime? FechaRevocacionUtc { get; set; }
    }
}

