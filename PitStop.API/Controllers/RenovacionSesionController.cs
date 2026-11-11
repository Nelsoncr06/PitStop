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

namespace PitStop.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/auth")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class RenovacionSesionController : ControllerBase
    {
        private readonly IServicioRenovacionSesion _servicio;
        private readonly ILogger<RenovacionSesionController> _logger;

        public RenovacionSesionController(IServicioRenovacionSesion servicio,
            ILogger<RenovacionSesionController> logger)
        {
            _servicio = servicio;
            _logger = logger;
        }

        [HttpPost("renovar")]
        [ProducesResponseType(typeof(TokenAcceso), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Renovar(CancellationToken cancellationToken)
        {
            if (!IdentidadToken.TryLeer(User, out int usuarioId, out var sesionId, out _))
                return Unauthorized();

            try
            {
                var token = await _servicio.RenovarAsync(usuarioId, sesionId, cancellationToken);
                if (token is null)
                    return Unauthorized();
                return Ok(token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                _logger.LogError(error, "No se pudo renovar la sesion.");
                return Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "No se pudo renovar la sesión.");
            }
        }
    }
}
