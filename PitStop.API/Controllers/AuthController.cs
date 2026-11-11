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
{
    [ApiController]
    [Route("api/auth")]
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
                var token = await _servicio.IniciarSesionAsync(solicitud, cancellationToken);
                if (token is null)
                    return Problem(statusCode: StatusCodes.Status401Unauthorized,
                        title: "Credenciales incorrectas");
                return Ok(token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                _logger.LogError(error, "No se pudo completar el inicio de sesion.");
                return Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "No se pudo completar el inicio de sesión.");
            }
        }
    }
}
