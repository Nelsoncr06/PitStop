using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Seguridad;
using PitStop.LogicaNegocio.Seguridad;

namespace PitStop.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/auth")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class SesionesController : ControllerBase
    {
        private readonly IServicioSesiones _sesiones;

        public SesionesController(IServicioSesiones sesiones) => _sesiones = sesiones;

        // Comprueba vigencia sin renovar la actividad ni exponer datos adicionales.
        [HttpGet("sesion")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult Consultar()
        {
            if (!IdentidadToken.TryLeer(User, out _, out _, out _))
                return Unauthorized();
            return NoContent();
        }

        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Cerrar(CancellationToken cancellationToken)
        {
            if (!IdentidadToken.TryLeer(User, out int usuarioId, out var sesionId, out _))
                return Unauthorized();

            await _sesiones.RevocarAsync(sesionId, usuarioId, cancellationToken);
            return NoContent();
        }
    }
}
