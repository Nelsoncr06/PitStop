using System;
using System.Globalization;
using System.Linq;
using System.Security.Claims;

namespace PitStop.API.Seguridad
{
    public static class IdentidadToken
    {
        // Llamar solo sobre la identidad ya autenticada por JwtBearer.
        public static bool TryLeer(ClaimsPrincipal? principal,
            out int usuarioId, out Guid sesionId, out string rol)
        {
            usuarioId = 0;
            sesionId = Guid.Empty;
            rol = string.Empty;
            if (principal?.Identity?.IsAuthenticated != true)
                return false;

            var usuarios = principal.FindAll("sub").ToArray();
            var sesiones = principal.FindAll("sid").ToArray();
            var roles = principal.FindAll("role").ToArray();
            if (usuarios.Length != 1 || sesiones.Length != 1 || roles.Length != 1)
                return false;

            if (!int.TryParse(usuarios[0].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out usuarioId) || usuarioId <= 0
                || !Guid.TryParseExact(sesiones[0].Value, "D", out sesionId)
                || sesionId == Guid.Empty)
                return false;

            rol = roles[0].Value;
            return rol is "Administrador" or "Recepcionista" or "Mecánico" or "Cliente";
        }
    }
}
