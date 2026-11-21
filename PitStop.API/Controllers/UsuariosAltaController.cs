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

// Permite a los administradores registrar nuevas cuentas de usuario en PitStop.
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
        // Recibe el servicio de creación y el registrador de errores por inyección de dependencias.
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
            // Obtiene del token el ID del administrador que solicita el registro.
            if (!IdentidadToken.TryLeer(User, out int administradorId, out _, out _))
                return Unauthorized();
            try
            {
                var resultado = await _servicio.CrearAsync(solicitud, administradorId, cancellationToken);
                // Traduce el resultado del servicio en la respuesta HTTP correspondiente.
                switch (resultado.Estado)
                {
                    case EstadoCreacionUsuario.Creado:
                        // Devuelve HTTP 201 con los datos del usuario y la URL para consultarlo.
                        return CreatedAtAction(nameof(UsuariosController.Obtener), "Usuarios",
                            new { id = resultado.Usuario!.Id }, resultado.Usuario);
                    case EstadoCreacionUsuario.CorreoDuplicado:
                        return Problem(statusCode: 409, title: "El correo ya está registrado.");
                    case EstadoCreacionUsuario.DatosInvalidos:
                        // Reúne los mensajes de validación en el detalle de la respuesta.
                        return Problem(statusCode: 400, title: "Datos de usuario inválidos.",
                            detail: string.Join(" ", resultado.Errores));
                    case EstadoCreacionUsuario.NoAutorizado:
                        return Forbid();
                    default:
                        throw new InvalidOperationException("Resultado de alta no reconocido.");
                }
            }
            // Propaga la cancelación cuando la solicitud fue cancelada.
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (ErrorAdministracion error) when (error.Motivo == MotivoAdministracion.Conflicto)
            {
                // Devuelve HTTP 409 cuando el servicio señala un conflicto mediante una excepción.
                return Problem(statusCode: 409, title: error.Message);
            }
            catch (Exception error)
            {
                // Registra el detalle del error y devuelve un mensaje genérico al cliente.
                _logger.LogError(error, "No se pudo crear el usuario.");
                return Problem(statusCode: 500, title: "No se pudo crear el usuario.");
            }
        }
    }
}