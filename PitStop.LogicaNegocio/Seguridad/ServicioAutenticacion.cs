using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.Entidades.Modelos;

// Valida las credenciales y crea la sesión antes de emitir el token de acceso.
namespace PitStop.LogicaNegocio.Seguridad
{
    public sealed class ServicioAutenticacion : IServicioAutenticacion
    {
        private static readonly HashSet<string> RolesPermitidos = new(StringComparer.Ordinal)
        {
            "Administrador",
            "Recepcionista",
            "Mecánico",
            "Cliente"
        };

        private readonly UserManager<Usuario> _usuarios;
        private readonly IServicioSesiones _sesiones;
        private readonly IEmisorToken _emisor;
        private readonly ILogger<ServicioAutenticacion> _logger;

        public ServicioAutenticacion(
            UserManager<Usuario> usuarios,
            IServicioSesiones sesiones,
            IEmisorToken emisor,
            ILogger<ServicioAutenticacion> logger)
        {
            _usuarios = usuarios;
            _sesiones = sesiones;
            _emisor = emisor;
            _logger = logger;
        }

        // realiza la validación de credenciales y la creación de la sesión antes de emitir el token de acceso.
        public async Task<TokenAcceso?> IniciarSesionAsync(
            LoginSolicitud solicitud,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(solicitud);
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(solicitud.Correo)
                || string.IsNullOrWhiteSpace(solicitud.Contrasena))
                return null;

            var usuario = await _usuarios.FindByEmailAsync(solicitud.Correo.Trim());
            if (usuario is null || !usuario.Activo)
                return null;

            // RF-01 exige que la cuenta tenga habilitado el bloqueo y que pueda iniciar sesión en ese momento.
            if (!_usuarios.SupportsUserLockout
                || !await _usuarios.GetLockoutEnabledAsync(usuario)
                || await _usuarios.IsLockedOutAsync(usuario))
                return null;

            cancellationToken.ThrowIfCancellationRequested();
            if (!await _usuarios.CheckPasswordAsync(usuario, solicitud.Contrasena))
            {
                // Identity registra el intento fallido y aplica el bloqueo configurado en Program.cs.
                var resultado = await _usuarios.AccessFailedAsync(usuario);
                if (!resultado.Succeeded)
                    _logger.LogWarning("No se pudo registrar un intento de acceso fallido.");

                return null;
            }

            // La cuenta debe tener exactamente un rol y este debe estar permitido en PitStop.
            var roles = await _usuarios.GetRolesAsync(usuario);
            if (roles.Count != 1 || !RolesPermitidos.Contains(roles[0]))
                return null;

            // Restablece el contador de intentos fallidos antes de abrir la sesión.
            var reinicio = await _usuarios.ResetAccessFailedCountAsync(usuario);
            if (!reinicio.Succeeded)
                return null;

            cancellationToken.ThrowIfCancellationRequested();
            Guid sesionId = await _sesiones.CrearAsync(usuario.Id, cancellationToken);

            try
            {
                // El emisor vuelve a comprobar el usuario, el rol y la sesión.
                return await _emisor.EmitirAsync(usuario.Id, sesionId, cancellationToken);
            }
            catch
            {
                try
                {
                    // Si falla la emisión, intenta revocar la sesión incluso si se canceló la solicitud.
                    await _sesiones.RevocarAsync(sesionId, usuario.Id, CancellationToken.None);
                }
                catch (Exception limpieza)
                {
                    _logger.LogError(limpieza, "No se pudo revocar una sesion sin token entregado.");
                }

                throw;
            }
        }
    }
}