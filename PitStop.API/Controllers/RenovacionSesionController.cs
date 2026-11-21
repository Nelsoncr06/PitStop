using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.LogicaNegocio.Seguridad;

// Permite renovar una sesión autenticada y obtener un nuevo token de acceso.
namespace PitStop.API.Controllers
{
    // Requiere que el usuario esté autenticado para acceder al controlador.
    [Authorize]
    [ApiController]
    [Route("api/auth")]
    // Evita que se almacenen en caché las respuestas que pueden contener un token.
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class RenovacionSesionController : ControllerBase
    {
        private readonly IServicioRenovacionSesion _servicio;
        private readonly ILogger<RenovacionSesionController> _logger;

        // Recibe por inyección de dependencias el servicio de renovación y el registrador de errores.
        public RenovacionSesionController(IServicioRenovacionSesion servicio,
            ILogger<RenovacionSesionController> logger)
        {
            _servicio = servicio;
            _logger = logger;
        }

        // POST /api/auth/renovar usa la identidad autenticada y no requiere un cuerpo.
        [HttpPost("renovar")]
        [ProducesResponseType(typeof(TokenAcceso), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Renovar(CancellationToken cancellationToken)
        {
            // Lee del token los identificadores del usuario y de la sesión. El último dato se descarta.
            if (!IdentidadToken.TryLeer(User, out int usuarioId, out var sesionId, out _))
                return Unauthorized();

            try
            {
                // El servicio verifica si la sesión se puede renovar y emite el nuevo token.
                var token = await _servicio.RenovarAsync(usuarioId, sesionId, cancellationToken);

                // Un resultado nulo indica que el servicio rechazó la renovación.
                if (token is null)
                    return Unauthorized();

                // Devuelve el nuevo token de acceso con HTTP 200.
                return Ok(token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Propaga la cancelación para que se gestione como tal.
                throw;
            }
            catch (Exception error)
            {
                // Guarda el detalle en el registro y devuelve un mensaje genérico con HTTP 500.
                _logger.LogError(error, "No se pudo renovar la sesion.");
                return Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "No se pudo renovar la sesión.");
            }
        }
    }
}