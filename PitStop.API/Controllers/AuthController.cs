using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.LogicaNegocio.Seguridad;

namespace PitStop.API.Controllers

// Controlador de autenticación que maneja las solicitudes de inicio de sesión y emisión de tokens.
{
    [ApiController]
    [Route("api/auth")]
    // Evita que las respuestas que contienen tokens se almacenen en caché.
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class AuthController : ControllerBase
    {
        private readonly IServicioAutenticacion _servicio;
        private readonly ILogger<AuthController> _logger;

        public AuthController(IServicioAutenticacion servicio, ILogger<AuthController> logger)
        {
            _servicio = servicio;
            _logger = logger;
        }

        // Endpoint para iniciar sesión y obtener un token de acceso.
        [AllowAnonymous]
        [HttpPost("login")]
        [ProducesResponseType(typeof(TokenAcceso), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Login([FromBody] LoginSolicitud solicitud,
            CancellationToken cancellationToken)
        {
            try
            {
                // Delega la autenticación y la emisión del token al servicio.
                var token = await _servicio.IniciarSesionAsync(solicitud, cancellationToken);
                if (token is null)
                    return Problem(statusCode: StatusCodes.Status401Unauthorized,
                        title: "Credenciales incorrectas");
                return Ok(token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Propaga la cancelación de la solicitud.
                throw;
            }
            catch (Exception error)
            {
                // Registra el detalle internamente y devuelve un mensaje genérico al cliente.
                _logger.LogError(error, "No se pudo completar el inicio de sesion.");
                return Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "No se pudo completar el inicio de sesión.");
            }
        }
    }
}