using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.LogicaNegocio.Clientes;

// Permite a administradores y recepcionistas editar e inactivar clientes.
namespace PitStop.API.Controllers;

[ApiController]
[Route("api/clientes")]
[Authorize(Roles = "Administrador,Recepcionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401)]
[ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 404)]
[ProducesResponseType(typeof(ProblemDetails), 409)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class ClientesEdicionController(IServicioEdicionClientes servicio, ILogger<ClientesEdicionController> logger)
    : ControllerBase
{
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ClienteConsulta), 200)]
    public async Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] EditarClienteSolicitud solicitud, CancellationToken ct)
    {
        // Obtiene del token el ID del usuario que realiza el cambio.
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        try { return Ok(await servicio.EditarAsync(id, solicitud, autorId, ct)); }
        catch (ErrorClientes error) { return Rechazo(error); }
        // Propaga la cancelación de la solicitud.
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo editar el cliente.");
            return Problem(statusCode: 500, title: "No se pudo editar el cliente.");
        }
    }
    
    [HttpPatch("{id:int}/inactivar")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        try
        {
            await servicio.InactivarAsync(id, autorId, ct);
            return NoContent();
        }
        catch (ErrorClientes error) { return Rechazo(error); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo inactivar el cliente.");
            return Problem(statusCode: 500, title: "No se pudo inactivar el cliente.");
        }
    }

    // Convierte los errores del servicio en respuestas HTTP para ambas operaciones.
    private IActionResult Rechazo(ErrorClientes error)
    {
        if (error.Motivo == MotivoErrorClientes.SinPermiso) return Forbid();
        int codigo = error.Motivo switch
        {
            MotivoErrorClientes.DatosInvalidos => 400,
            MotivoErrorClientes.NoEncontrado => 404,
            MotivoErrorClientes.Conflicto => 409,
            _ => 500
        };
        if (codigo == 500) logger.LogError(error, "Motivo de rechazo de cliente desconocido.");
        return Problem(statusCode: codigo, title: codigo == 500 ? "No se pudo modificar el cliente." : error.Message);
    }
}