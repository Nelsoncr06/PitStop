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

// Esta clase representa un controlador de API para la creación de clientes en el sistema PitStop. Proporciona
// un endpoint HTTP POST para registrar nuevos clientes, manejando la autorización, validación de datos y posibles errores durante el proceso de creación.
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
        // Obtiene del token el ID del usuario que realiza el registro.
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _))
            return Unauthorized();

        try
        {
            var cliente = await servicio.CrearAsync(solicitud, autorId, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, cliente);
        }
        catch (ErrorClientes error)
        {
            // Convierte los rechazos del servicio en respuestas HTTP según el motivo.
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
            // Propaga la cancelación de la solicitud.
            throw;
        }
        catch (Exception error)
        {
            // Registra el detalle internamente y devuelve un mensaje genérico al cliente.
            logger.LogError(error, "No se pudo registrar el cliente.");
            return Problem(statusCode: 500, title: "No se pudo registrar el cliente.");
        }
    }
}