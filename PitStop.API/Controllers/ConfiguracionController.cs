using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.LogicaNegocio.Administracion;

namespace PitStop.API.Controllers;

[ApiController, Route("api/configuracion"), Authorize(Roles = "Administrador")]
[TypeFilter(typeof(ErroresAdministracion))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403), ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class ConfiguracionController(ServicioAdministracion servicio) : ControllerBase
{
    [HttpGet, ProducesResponseType(typeof(ConfiguracionConsulta), 200)]
    public async Task<IActionResult> Consultar(CancellationToken ct) => Ok(await servicio.ConsultarAsync(ct));

    [HttpPatch, ProducesResponseType(typeof(ConfiguracionConsulta), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 400), ProducesResponseType(typeof(ProblemDetails), 409)]
    public async Task<IActionResult> Cambiar(CambiarConfiguracionSolicitud solicitud, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        return Ok(await servicio.CambiarAsync(autorId, solicitud, ct));
    }
}
