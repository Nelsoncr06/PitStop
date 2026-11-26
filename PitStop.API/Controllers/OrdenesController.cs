using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.LogicaNegocio.Ordenes;

// Gestiona las órdenes de trabajo, sus diagnósticos y detalles, y permite consultar el historial por vehículo.
namespace PitStop.API.Controllers;

[ApiController, Route("api/ordenes")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico,Cliente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 400), ProducesResponseType(typeof(ProblemDetails), 404)]
[ProducesResponseType(typeof(ProblemDetails), 409), ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class OrdenesController(IServicioOrdenes servicio, ILogger<OrdenesController> logger) : ControllerBase
{
    [HttpPost, Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(OrdenConsulta), 201)]
    public Task<IActionResult> Crear([FromBody] CrearOrdenSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) =>
        {
            var orden = await servicio.CrearAsync(solicitud, autor, ct);
            // Incluye la URL de consulta de la orden recién creada.
            return CreatedAtAction(nameof(Obtener), new { id = orden.Id }, orden);
        }, ct);

    // Ruta de RF-10; reutiliza el servicio, la identidad y los errores de órdenes.
    [HttpGet("{id:int}"), ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async (usuario, rol) =>
        {
            var orden = await servicio.ObtenerAsync(id, usuario, rol, ct);
            return orden is null ? NotFound() : Ok(orden);
        }, ct);

    
    [HttpGet, ProducesResponseType(typeof(PaginaOrdenes), 200)]
    public Task<IActionResult> Listar([FromQuery] ConsultaOrdenesSolicitud consulta, CancellationToken ct) =>
        Ejecutar(async (usuario, rol) => Ok(await servicio.ListarAsync(consulta, usuario, rol, ct)), ct);

    // Ruta de RF-10; reutiliza el servicio, la identidad y los errores de órdenes.
    [HttpGet("~/api/vehiculos/{vehiculoId:int}/historial"), ProducesResponseType(typeof(PaginaHistorial), 200)]
    public Task<IActionResult> Historial([Range(1, int.MaxValue)] int vehiculoId,
        [FromQuery] ConsultaHistorialSolicitud consulta, CancellationToken ct) =>
        Ejecutar(async (usuario, rol) => Ok(await servicio.HistorialAsync(vehiculoId, consulta, usuario, rol, ct)), ct);

    // Rutas de RF-11 y RF-12; reutilizan el servicio, la identidad y los errores de órdenes.
    [HttpPatch("{id:int}/mecanico"), Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> Asignar([Range(1, int.MaxValue)] int id, [FromBody] AsignarMecanicoSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) => Ok(await servicio.AsignarAsync(id, solicitud, autor, ct)), ct);

    [HttpPatch("{id:int}/estado"), Authorize(Roles = "Administrador,Recepcionista,Mecánico")]
    [ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> CambiarEstado([Range(1, int.MaxValue)] int id, [FromBody] CambiarEstadoOrdenSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) => Ok(await servicio.CambiarEstadoAsync(id, solicitud, autor, ct)), ct);

    [HttpPut("{id:int}/diagnostico"), Authorize(Roles = "Administrador,Mecánico")]
    [ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> GuardarDiagnostico([Range(1, int.MaxValue)] int id, [FromBody] GuardarDiagnosticoSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) => Ok(await servicio.GuardarDiagnosticoAsync(id, solicitud, autor, ct)), ct);

    [HttpPost("{id:int}/detalles"), Authorize(Roles = "Administrador,Mecánico")]
    [ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> CrearLinea([Range(1, int.MaxValue)] int id, [FromBody] GuardarLineaOrdenSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) => Ok(await servicio.CrearLineaAsync(id, solicitud, autor, ct)), ct);

    [HttpPut("{id:int}/detalles/{lineaId:int}"), Authorize(Roles = "Administrador,Mecánico")]
    [ProducesResponseType(typeof(OrdenConsulta), 200)]
    public Task<IActionResult> EditarLinea([Range(1, int.MaxValue)] int id, [Range(1, int.MaxValue)] int lineaId,
        [FromBody] GuardarLineaOrdenSolicitud solicitud, CancellationToken ct) =>
        Ejecutar(async (autor, _) => Ok(await servicio.EditarLineaAsync(id, lineaId, solicitud, autor, ct)), ct);

    // Comparte la lectura de la identidad y el manejo de errores entre las acciones.
    private async Task<IActionResult> Ejecutar(Func<int, string, Task<IActionResult>> accion, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int usuarioId, out _, out string rol)) return Unauthorized();
        try { return await accion(usuarioId, rol); }
        catch (ErrorOrdenes error)
        {
            // Convierte el motivo de rechazo del servicio en la respuesta HTTP correspondiente.
            if (error.Motivo == MotivoErrorOrdenes.SinPermiso) return Forbid();
            int codigo = error.Motivo switch
            {
                MotivoErrorOrdenes.DatosInvalidos => 400,
                MotivoErrorOrdenes.NoEncontrado => 404,
                MotivoErrorOrdenes.Conflicto => 409,
                _ => 500
            };
            if (codigo == 500) logger.LogError(error, "Motivo de error de órdenes desconocido.");
            return Problem(statusCode: codigo, title: codigo == 500 ? "No se pudo procesar la orden." : error.Message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo procesar la orden.");
            return Problem(statusCode: 500, title: "No se pudo procesar la orden.");
        }
    }
}