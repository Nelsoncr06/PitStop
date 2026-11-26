using System;
using System.Globalization;
using System.Linq;
using System.Security.Claims;

// Extrae el ID del usuario, el ID de la sesión y el rol de una identidad autenticada.
namespace PitStop.API.Seguridad
{
    public static class IdentidadToken
    {
        // Llamar solo sobre la identidad ya autenticada por JwtBearer.
        // Usar los valores de salida únicamente cuando el método devuelve true.
        public static bool TryLeer(
            ClaimsPrincipal? principal,
            out int usuarioId,
            out Guid sesionId,
            out string rol)
        {
            usuarioId = 0;
            sesionId = Guid.Empty;
            rol = string.Empty;

            if (principal?.Identity?.IsAuthenticated != true)
                return false;

            // Exige exactamente un valor para cada dato de identidad.
            var usuarios = principal.FindAll("sub").ToArray();
            var sesiones = principal.FindAll("sid").ToArray();
            var roles = principal.FindAll("role").ToArray();

            if (usuarios.Length != 1 || sesiones.Length != 1 || roles.Length != 1)
                return false;

            // El ID de usuario debe ser positivo, sin signo ni espacios.
            // La sesión debe tener un GUID con guiones y distinto de Guid.Empty.
            if (!int.TryParse(
                    usuarios[0].Value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out usuarioId)
                || usuarioId <= 0
                || !Guid.TryParseExact(sesiones[0].Value, "D", out sesionId)
                || sesionId == Guid.Empty)
                return false;

            // Acepta únicamente los nombres exactos de los roles definidos en PitStop.
            rol = roles[0].Value;
            return rol is "Administrador" or "Recepcionista" or "Mecánico" or "Cliente";
        }
    }
}