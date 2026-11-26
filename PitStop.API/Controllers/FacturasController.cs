using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.LogicaNegocio.Facturacion;

// Gestiona la emisión, consulta, descarga, reenvío, anulación y reemisión de facturas, además del registro de pagos.
namespace PitStop.API.Controllers;

[ApiController, Route("api/facturas"), Authorize]
// Centraliza el manejo de errores mediante el filtro compartido.
[TypeFilter(typeof(ErroresAdministracion))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FacturasController(ServicioFacturacion servicio) : ControllerBase
{
    // La ruta absoluta vincula la emisión con la orden de trabajo.
    [HttpPost("~/api/ordenes/{id:int}/factura"), Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(FacturaEmitida), 201), ProducesResponseType(401), ProducesResponseType(403)]
    [ProducesResponseType(typeof(ProblemDetails), 400), ProducesResponseType(typeof(ProblemDetails), 404)]
    [ProducesResponseType(typeof(ProblemDetails), 409), ProducesResponseType(typeof(ProblemDetails), 500)]
    public async Task<IActionResult> Emitir([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        return StatusCode(201, await servicio.EmitirAsync(id, autorId, ct));
    }

    // La ruta absoluta vincula el registro de pago con la factura.
    [HttpPost("{id:int}/pagos"), Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(PagoRegistrado), 200), ProducesResponseType(401), ProducesResponseType(403)]
    [ProducesResponseType(typeof(ProblemDetails), 400), ProducesResponseType(typeof(ProblemDetails), 404)]
    [ProducesResponseType(typeof(ProblemDetails), 409), ProducesResponseType(typeof(ProblemDetails), 500)]
    public async Task<IActionResult> RegistrarPago([Range(1, int.MaxValue)] int id,
        [FromBody] RegistrarPagoSolicitud solicitud, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        return Ok(await servicio.RegistrarPagoAsync(id, solicitud, autorId, ct));
    }

    // La ruta absoluta vincula la consulta con la orden de trabajo.
    [HttpGet, Authorize(Roles = "Administrador,Recepcionista,Cliente")]
    public async Task<IActionResult> Listar([FromQuery] FiltroFacturas filtro, CancellationToken ct)
    {
        // El servicio usa el ID y el rol para determinar qué facturas puede consultar el usuario.
        if (!IdentidadToken.TryLeer(User, out int usuario, out _, out string rol)) return Unauthorized();
        return Ok(await servicio.BuscarAsync(filtro, usuario, rol, ct));
    }

    // La ruta absoluta vincula la consulta con la orden de trabajo.
    [HttpGet("{id:int}"), Authorize(Roles = "Administrador,Recepcionista,Cliente")]
    public async Task<IActionResult> Detalle([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int usuario, out _, out string rol)) return Unauthorized();
        return Ok(await servicio.DetalleAsync(id, usuario, rol, ct));
    }

    // La ruta absoluta vincula la descarga con la orden de trabajo.
    [HttpGet("{id:int}/pdf"), Authorize(Roles = "Administrador,Recepcionista,Cliente")]
    [ProducesResponseType(typeof(FileContentResult), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 404), ProducesResponseType(typeof(ProblemDetails), 409)]
    public async Task<IActionResult> Descargar([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int usuario, out _, out string rol)) return Unauthorized();
        return File(await servicio.DocumentoAsync(id, usuario, rol, ct), "application/pdf", $"Factura-{id}.pdf");
    }

    // La ruta absoluta vincula el reenvío con la orden de trabajo.
    [HttpPost("{id:int}/reenviar"), Authorize(Roles = "Administrador,Recepcionista")]
    public async Task<IActionResult> Reenviar([Range(1, int.MaxValue)] int id, ReenviarFacturaSolicitud solicitud, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autor, out _, out _)) return Unauthorized();
        int envioId = await servicio.ReenviarAsync(id, autor, solicitud.Destino, ct);
        // Confirma la aceptación de la solicitud y devuelve el identificador del envío.
        return Accepted(new { envioId });
    }

    // La ruta absoluta vincula la anulación con la orden de trabajo.
    [HttpPatch("{id:int}/anular"), Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Anular([Range(1, int.MaxValue)] int id, AnularFacturaSolicitud solicitud, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autor, out _, out _)) return Unauthorized();
        await servicio.AnularAsync(id, autor, solicitud.Motivo, ct);
        return NoContent();
    }

    // La ruta absoluta vincula la reemisión con la orden de trabajo.
    [HttpPost("{id:int}/reemision"), Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Reemitir([Range(1, int.MaxValue)] int id, AnularFacturaSolicitud solicitud, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autor, out _, out _)) return Unauthorized();
        return Ok(await servicio.ReemitirAsync(id, autor, solicitud.Motivo, ct));
    }
}