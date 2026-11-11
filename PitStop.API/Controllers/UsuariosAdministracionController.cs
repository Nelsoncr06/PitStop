using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Administracion;

namespace PitStop.API.Controllers;

[ApiController, Route("api/usuarios"), Authorize(Roles = "Administrador")]
[TypeFilter(typeof(ErroresAdministracion))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403), ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 404), ProducesResponseType(typeof(ProblemDetails), 409)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class UsuariosAdministracionController(ServicioAdministracion servicio) : ControllerBase
{
    [HttpPut("{id:int}"), ProducesResponseType(typeof(UsuarioConsulta), 200)]
    public async Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] EditarUsuarioSolicitud solicitud,
        CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        return Ok(await servicio.EditarAsync(autorId, id, solicitud, ct));
    }

    [HttpPatch("{id:int}/inactivar"), ProducesResponseType(204)]
    public async Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        await servicio.InactivarAsync(autorId, id, ct);
        return NoContent();
    }
}
