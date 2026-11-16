using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.LogicaNegocio.Catalogos;

namespace PitStop.API.Controllers;

[Route("api/obd/codigos")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico")]
public sealed class CodigosObdController(IServicioCatalogos servicio, ILogger<CodigosObdController> logger)
    : CatalogosControllerBase(logger)
{
    [HttpGet]
    [ProducesResponseType(typeof(PaginaCatalogo<CodigoObdConsulta>), 200)]
    public Task<IActionResult> Listar([FromQuery] ConsultaCatalogoSolicitud s, CancellationToken ct) =>
        Ejecutar(async _ => Ok(await servicio.ListarCodigosAsync(s, ct)), ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CodigoObdConsulta), 200)]
    public Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async _ => { var x = await servicio.ObtenerCodigoAsync(id, ct); return x is null ? NotFound() : Ok(x); }, ct);

    [HttpPost]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(CodigoObdConsulta), 201)]
    public Task<IActionResult> Crear([FromBody] CodigoObdSolicitud s, CancellationToken ct) =>
        Ejecutar(async autor =>
        {
            var x = await servicio.CrearCodigoAsync(s, autor, ct);
            return CreatedAtAction(nameof(Obtener), new { id = x.Id }, x);
        }, ct);

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(CodigoObdConsulta), 200)]
    public Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] CodigoObdSolicitud s, CancellationToken ct) =>
        Ejecutar(async autor => Ok(await servicio.EditarCodigoAsync(id, s, autor, ct)), ct);

    [HttpPatch("{id:int}/inactivar")]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(204)]
    public Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async autor => { await servicio.InactivarCodigoAsync(id, autor, ct); return NoContent(); }, ct);

    [HttpPost("inicializar")]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(ResultadoInicializacionObd), 200)]
    public Task<IActionResult> Inicializar(CancellationToken ct) =>
        Ejecutar(async autor => Ok(await servicio.InicializarObdAsync(autor, ct)), ct);
}
