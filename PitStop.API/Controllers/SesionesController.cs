using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Seguridad;
using PitStop.LogicaNegocio.Seguridad;

// Permite consultar la sesión actual y cerrarla desde la API de autenticación.
namespace PitStop.API.Controllers
{
    // Ambas operaciones requieren un usuario autenticado.
    [Authorize]
    [ApiController]
    [Route("api/auth")]
    // Evita que las respuestas relacionadas con la sesión se almacenen en caché.
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class SesionesController : ControllerBase
    {
        private readonly IServicioSesiones _sesiones;

        // Recibe por inyección de dependencias el servicio que revoca las sesiones.
        public SesionesController(IServicioSesiones sesiones) => _sesiones = sesiones;

        // Comprueba vigencia sin renovar la actividad ni exponer datos adicionales.
        [HttpGet("sesion")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult Consultar()
        {
            // Solo comprueba que se puedan leer los datos de identidad del token y descarta los valores.
            if (!IdentidadToken.TryLeer(User, out _, out _, out _))
                return Unauthorized();
            // Confirma la consulta con HTTP 204 y sin cuerpo de respuesta.
            return NoContent();
        }

        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Cerrar(CancellationToken cancellationToken)
        {
            // Toma los identificadores del usuario y de la sesión del token autenticado.
            if (!IdentidadToken.TryLeer(User, out int usuarioId, out var sesionId, out _))
                return Unauthorized();

            // Espera a que el servicio revoque esa sesión antes de confirmar el cierre.
            await _sesiones.RevocarAsync(sesionId, usuarioId, cancellationToken);
            return NoContent();
        }
    }
}