using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.LogicaNegocio.Clientes;

namespace PitStop.API.Controllers;

[ApiController]
[Route("api/clientes")]
[Authorize(Roles = "Administrador,Recepcionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ClientesAltaController(IServicioCreacionClientes servicio,
    ILogger<ClientesAltaController> logger) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ClienteConsulta), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Crear([FromBody] CrearClienteSolicitud solicitud, CancellationToken cancellationToken)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _))
            return Unauthorized();

        try
        {
            var cliente = await servicio.CrearAsync(solicitud, autorId, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, cliente);
        }
        catch (ErrorClientes error)
        {
            switch (error.Motivo)
            {
                case MotivoErrorClientes.DatosInvalidos:
                    return Problem(statusCode: 400, title: "Datos de cliente inválidos.", detail: error.Message);
                case MotivoErrorClientes.SinPermiso:
                    return Forbid();
                case MotivoErrorClientes.Conflicto:
                    return Problem(statusCode: 409, title: error.Message);
                default:
                    logger.LogError(error, "Se recibió un motivo de rechazo de cliente desconocido.");
                    return Problem(statusCode: 500, title: "No se pudo registrar el cliente.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo registrar el cliente.");
            return Problem(statusCode: 500, title: "No se pudo registrar el cliente.");
        }
    }
}
