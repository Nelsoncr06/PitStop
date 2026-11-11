using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Usuarios;

namespace PitStop.API.Controllers
{
    [Authorize(Roles = "Administrador")]
    [ApiController]
    [Route("api/usuarios")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class UsuariosController : ControllerBase
    {
        private readonly IServicioUsuariosConsulta _servicio;
        private readonly ILogger<UsuariosController> _logger;
        public UsuariosController(IServicioUsuariosConsulta servicio, ILogger<UsuariosController> logger)
        {
            _servicio = servicio;
            _logger = logger;
        }

        [HttpGet]
        [ProducesResponseType(typeof(IReadOnlyList<UsuarioConsulta>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Listar(CancellationToken cancellationToken)
        {
            try { return Ok(await _servicio.ListarAsync(cancellationToken)); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                _logger.LogError(error, "No se pudo consultar usuarios.");
                return Problem(statusCode: 500, title: "No se pudo consultar los usuarios.");
            }
        }

        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(UsuarioConsulta), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Obtener([FromRoute, Range(1, int.MaxValue)] int id,
            CancellationToken cancellationToken)
        {
            try
            {
                var usuario = await _servicio.ObtenerAsync(id, cancellationToken);
                if (usuario is null)
                    return Problem(statusCode: 404, title: "Usuario no encontrado.");
                return Ok(usuario);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                _logger.LogError(error, "No se pudo consultar el usuario.");
                return Problem(statusCode: 500, title: "No se pudo consultar el usuario.");
            }
        }
    }
}
