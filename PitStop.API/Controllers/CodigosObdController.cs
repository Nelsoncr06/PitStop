using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.LogicaNegocio.Catalogos;

// Expone la consulta del catálogo de códigos OBD y reserva su gestión al rol Administrador.
namespace PitStop.API.Controllers;

[Route("api/obd/codigos")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico")]
public sealed class CodigosObdController(IServicioCatalogos servicio, ILogger<CodigosObdController> logger)
    : CatalogosControllerBase(logger)
{
    // La clase base obtiene la identidad del usuario y maneja los errores del catálogo.
    [HttpGet]
    [ProducesResponseType(typeof(PaginaCatalogo<CodigoObdConsulta>), 200)]
    public Task<IActionResult> Listar([FromQuery] ConsultaCatalogoSolicitud s, CancellationToken ct) =>
        Ejecutar(async _ => Ok(await servicio.ListarCodigosAsync(s, ct)), ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CodigoObdConsulta), 200)]
    public Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async _ => { var x = await servicio.ObtenerCodigoAsync(id, ct); return x is null ? NotFound() : Ok(x); }, ct);

    // Los métodos de creación, edición e inactivación requieren el rol Administrador.
    [HttpPost]
    [Authorize(Roles = "Administrador")]
    [ProducesResponseType(typeof(CodigoObdConsulta), 201)]
    public Task<IActionResult> Crear([FromBody] CodigoObdSolicitud s, CancellationToken ct) =>
        Ejecutar(async autor =>
        {
            var x = await servicio.CrearCodigoAsync(s, autor, ct);
            // Incluye en la respuesta la URL de consulta del código recién creado.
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