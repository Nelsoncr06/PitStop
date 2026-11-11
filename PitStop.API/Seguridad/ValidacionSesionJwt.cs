using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;

namespace PitStop.API.Seguridad
{
    public sealed class ValidacionSesionJwt : JwtBearerEvents
    {
        private readonly IServicioSesiones _sesiones;
        private readonly UserManager<Usuario> _usuarios;

        public ValidacionSesionJwt(IServicioSesiones sesiones, UserManager<Usuario> usuarios)
        {
            _sesiones = sesiones;
            _usuarios = usuarios;
        }

        public override async Task TokenValidated(TokenValidatedContext context)
        {
            // JwtBearer ya comprobo firma, emisor, audiencia y vencimiento.
            if (!IdentidadToken.TryLeer(context.Principal, out int usuarioId,
                    out var sesionId, out string rol)
                || !await _sesiones.EsValidaAsync(sesionId, usuarioId,
                    context.HttpContext.RequestAborted))
            {
                context.Fail("La autenticación no es válida.");
                return;
            }

            var usuario = await _usuarios.FindByIdAsync(
                usuarioId.ToString(CultureInfo.InvariantCulture));
            if (usuario is null || !usuario.Activo)
            {
                context.Fail("La autenticación no es válida.");
                return;
            }

            // Un JWT anterior no conserva privilegios despues de cambiar el rol.
            var rolesActuales = await _usuarios.GetRolesAsync(usuario);
            if (rolesActuales.Count != 1 || rolesActuales[0] != rol)
                context.Fail("La autenticación no es válida.");

            // Validar o consultar NO actualiza la ultima actividad de la sesion.
        }
    }
}
