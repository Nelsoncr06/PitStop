using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Usuarios;

namespace PitStop.API.Controllers
{
    [Authorize(Roles = "Administrador")]
    [ApiController]
    [Route("api/usuarios")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class UsuariosAltaController : ControllerBase
    {
        private readonly IServicioCreacionUsuarios _servicio;
        private readonly ILogger<UsuariosAltaController> _logger;
        public UsuariosAltaController(IServicioCreacionUsuarios servicio, ILogger<UsuariosAltaController> logger)
        { _servicio = servicio; _logger = logger; }

        [HttpPost]
        [ProducesResponseType(typeof(UsuarioConsulta), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Crear([FromBody] CrearUsuarioSolicitud solicitud,
            CancellationToken cancellationToken)
        {
            if (!IdentidadToken.TryLeer(User, out int administradorId, out _, out _))
                return Unauthorized();
            try
            {
                var resultado = await _servicio.CrearAsync(solicitud, administradorId, cancellationToken);
                switch (resultado.Estado)
                {
                    case EstadoCreacionUsuario.Creado:
                        return CreatedAtAction(nameof(UsuariosController.Obtener), "Usuarios",
                            new { id = resultado.Usuario!.Id }, resultado.Usuario);
                    case EstadoCreacionUsuario.CorreoDuplicado:
                        return Problem(statusCode: 409, title: "El correo ya está registrado.");
                    case EstadoCreacionUsuario.DatosInvalidos:
                        return Problem(statusCode: 400, title: "Datos de usuario inválidos.",
                            detail: string.Join(" ", resultado.Errores));
                    case EstadoCreacionUsuario.NoAutorizado:
                        return Forbid();
                    default:
                        throw new InvalidOperationException("Resultado de alta no reconocido.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (ErrorAdministracion error) when (error.Motivo == MotivoAdministracion.Conflicto)
            {
                return Problem(statusCode: 409, title: error.Message);
            }
            catch (Exception error)
            {
                _logger.LogError(error, "No se pudo crear el usuario.");
                return Problem(statusCode: 500, title: "No se pudo crear el usuario.");
            }
        }
    }
}
