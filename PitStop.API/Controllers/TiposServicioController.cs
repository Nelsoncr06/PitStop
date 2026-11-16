using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.LogicaNegocio.Catalogos;

namespace PitStop.API.Controllers;

[Route("api/tipos-servicio")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico")]
public sealed class TiposServicioController(IServicioCatalogos servicio, ILogger<TiposServicioController> logger)
    : CatalogosControllerBase(logger)
{
    [HttpGet]
    [ProducesResponseType(typeof(PaginaCatalogo<TipoServicioConsulta>), 200)]
    public Task<IActionResult> Listar([FromQuery] ConsultaCatalogoSolicitud s, CancellationToken ct) =>
        Ejecutar(async _ => Ok(await servicio.ListarTiposAsync(s, ct)), ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TipoServicioConsulta), 200)]
    public Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async _ => { var x = await servicio.ObtenerTipoAsync(id, ct); return x is null ? NotFound() : Ok(x); }, ct);

    [HttpPost]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(TipoServicioConsulta), 201)]
    public Task<IActionResult> Crear([FromBody] TipoServicioSolicitud s, CancellationToken ct) =>
        Ejecutar(async autor =>
        {
            var x = await servicio.CrearTipoAsync(s, autor, ct);
            return CreatedAtAction(nameof(Obtener), new { id = x.Id }, x);
        }, ct);

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(TipoServicioConsulta), 200)]
    public Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] TipoServicioSolicitud s, CancellationToken ct) =>
        Ejecutar(async autor => Ok(await servicio.EditarTipoAsync(id, s, autor, ct)), ct);

    [HttpPatch("{id:int}/inactivar")]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(204)]
    public Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async autor => { await servicio.InactivarTipoAsync(id, autor, ct); return NoContent(); }, ct);
}
