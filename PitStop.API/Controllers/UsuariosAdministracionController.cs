using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Administracion;

// Permite a los administradores editar e inactivar cuentas de usuario.
namespace PitStop.API.Controllers;

[ApiController, Route("api/usuarios"), Authorize(Roles = "Administrador")]
// Usa el filtro compartido para convertir errores administrativos en respuestas HTTP.
[TypeFilter(typeof(ErroresAdministracion))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403), ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 404), ProducesResponseType(typeof(ProblemDetails), 409)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class UsuariosAdministracionController(ServicioAdministracion servicio) : ControllerBase
{
    // Recibe el ID de la cuenta en la ruta y los datos de edición en el cuerpo de la solicitud.
    [HttpPut("{id:int}"), ProducesResponseType(typeof(UsuarioConsulta), 200)]
    public async Task<IActionResult> Editar([Range(1, int.MaxValue)] int id, [FromBody] EditarUsuarioSolicitud solicitud,
        CancellationToken ct)
    {
        // Lee del token el ID del administrador que realiza el cambio.
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        // Pasa al servicio ambos identificadores y devuelve los datos actualizados con HTTP 200.
        return Ok(await servicio.EditarAsync(autorId, id, solicitud, ct));
    }

    [HttpPatch("{id:int}/inactivar"), ProducesResponseType(204)]
    public async Task<IActionResult> Inactivar([Range(1, int.MaxValue)] int id, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        // Espera a que el servicio complete la inactivación antes de confirmar con HTTP 204.
        await servicio.InactivarAsync(autorId, id, ct);
        return NoContent();
    }
}