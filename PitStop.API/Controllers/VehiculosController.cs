using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Vehiculos;
using PitStop.LogicaNegocio.Vehiculos;

namespace PitStop.API.Controllers;

[ApiController]
[Route("api/vehiculos")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico,Cliente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 404)]
[ProducesResponseType(typeof(ProblemDetails), 409)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class VehiculosController(IServicioVehiculos servicio, ILogger<VehiculosController> logger) : ControllerBase
{
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(VehiculoConsulta), 200)]
    public Task<IActionResult> Obtener([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async (usuario, rol) =>
        {
            var v = await servicio.ObtenerAsync(id, usuario, rol, ct);
            return v is null ? NotFound() : Ok(v);
        }, ct);

    [HttpGet]
    [ProducesResponseType(typeof(PaginaVehiculos), 200)]
    public Task<IActionResult> Listar([FromQuery] ConsultaVehiculosSolicitud consulta, CancellationToken ct) =>
        Ejecutar(async (usuario, rol) => Ok(await servicio.ListarAsync(consulta, usuario, rol, ct)), ct);

    [HttpPost]
    [Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(VehiculoConsulta), 201)]
    public Task<IActionResult> Crear([FromBody] CrearVehiculoSolicitud s, CancellationToken ct) =>
        Ejecutar(async (usuario, _) =>
        {
            var v = await servicio.CrearAsync(s, usuario, ct);
            return CreatedAtAction(nameof(Obtener), new { id = v.Id }, v);
        }, ct);

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(VehiculoConsulta), 200)]
    public Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] EditarVehiculoSolicitud s, CancellationToken ct) =>
        Ejecutar(async (usuario, _) => Ok(await servicio.EditarAsync(id, s, usuario, ct)), ct);

    [HttpPatch("{id:int}/inactivar")]
    [Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(204)]
    public Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        Ejecutar(async (usuario, _) => { await servicio.InactivarAsync(id, usuario, ct); return NoContent(); }, ct);

    [HttpPatch("{id:int}/propietario")]
    [Authorize(Roles = "Administrador,Recepcionista")]
    [ProducesResponseType(typeof(VehiculoConsulta), 200)]
    public Task<IActionResult> Transferir([Range(1, int.MaxValue)] int id, [FromBody] TransferirVehiculoSolicitud s, CancellationToken ct) =>
        Ejecutar(async (usuario, _) => Ok(await servicio.TransferirAsync(id, s, usuario, ct)), ct);

    private async Task<IActionResult> Ejecutar(Func<int, string, Task<IActionResult>> accion, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int usuario, out _, out string rol)) return Unauthorized();
        try { return await accion(usuario, rol); }
        catch (ErrorVehiculos error)
        {
            if (error.Motivo == MotivoErrorVehiculos.SinPermiso) return Forbid();
            int codigo = error.Motivo switch
            {
                MotivoErrorVehiculos.DatosInvalidos => 400,
                MotivoErrorVehiculos.NoEncontrado => 404,
                MotivoErrorVehiculos.Conflicto => 409,
                _ => 500
            };
            return Problem(statusCode: codigo, title: codigo == 500 ? "No se pudo procesar el vehículo." : error.Message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo procesar el vehículo.");
            return Problem(statusCode: 500, title: "No se pudo procesar el vehículo.");
        }
    }
}
