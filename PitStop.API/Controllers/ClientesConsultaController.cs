using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.API.Seguridad;
using PitStop.LogicaNegocio.Clientes;

// Expone el listado paginado de clientes y la consulta por identificador.
namespace PitStop.API.Controllers;

[ApiController]
[Route("api/clientes")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico,Cliente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401)]
[ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class ClientesConsultaController(IServicioConsultaClientes servicio,
    ILogger<ClientesConsultaController> logger) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PaginaClientes), 200)]
    public async Task<IActionResult> Listar([FromQuery] ConsultaClientesSolicitud consulta, CancellationToken cancellationToken)
    {
        // Lee el ID y el rol del usuario para que el servicio aplique los permisos de consulta.
        if (!IdentidadToken.TryLeer(User, out int usuarioId, out _, out string rol)) return Unauthorized();
        try
        {
            return Ok(await servicio.ListarAsync(consulta, usuarioId, rol, cancellationToken));
        }
        catch (ErrorClientes error) when (error.Motivo == MotivoErrorClientes.DatosInvalidos)
        {
            return Problem(statusCode: 400, title: "Consulta de clientes inválida.", detail: error.Message);
        }
        catch (ErrorClientes error) when (error.Motivo == MotivoErrorClientes.SinPermiso) { return Forbid(); }
        // Propaga la cancelación de la solicitud.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo consultar la lista de clientes.");
            return Problem(statusCode: 500, title: "No se pudo consultar la lista de clientes.");
        }
    }

    // Consulta un cliente por su identificador.
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ClienteConsulta), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken cancellationToken)
    {
        if (!IdentidadToken.TryLeer(User, out int usuarioId, out _, out string rol)) return Unauthorized();
        try
        {
            var cliente = await servicio.ObtenerAsync(id, usuarioId, rol, cancellationToken);
            if (cliente is null) return Problem(statusCode: 404, title: "No se encontró el cliente.");
            return Ok(cliente);
        }
        catch (ErrorClientes error) when (error.Motivo == MotivoErrorClientes.DatosInvalidos)
        {
            return Problem(statusCode: 400, title: "Identificador de cliente inválido.", detail: error.Message);
        }
        catch (ErrorClientes error) when (error.Motivo == MotivoErrorClientes.SinPermiso) { return Forbid(); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            // Registra el detalle del error y devuelve un mensaje genérico.
            logger.LogError(error, "No se pudo consultar el cliente.");
            return Problem(statusCode: 500, title: "No se pudo consultar el cliente.");
        }
    }
}