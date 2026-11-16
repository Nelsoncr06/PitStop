using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Seguridad;
using PitStop.LogicaNegocio.Mantenimiento;
using PitStop.Entidades.DTOs.Mantenimiento;

namespace PitStop.API.Controllers;

[ApiController, Route("api/alertas")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico,Cliente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AlertasController(ServicioAlertas alertas) : ControllerBase
{
    [HttpGet, ProducesResponseType(typeof(AlertaConsulta[]), 200)]
    public async Task<IActionResult> Consultar([FromQuery, Range(1, int.MaxValue)] int? vehiculoId,
        [FromQuery, Range(1, int.MaxValue)] int? clienteId,
        [FromQuery, RegularExpression("^(Próximo|Vencido|Cerrada)$")] string? estado, CancellationToken ct)
    {
        if (!IdentidadToken.TryLeer(User, out int usuarioId, out _, out string rol)) return Unauthorized();
        return Ok(await alertas.ConsultarAsync(usuarioId, rol, vehiculoId, clienteId, estado, ct));
    }
}
