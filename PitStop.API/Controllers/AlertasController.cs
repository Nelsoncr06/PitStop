using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Seguridad;
using PitStop.LogicaNegocio.Mantenimiento;
using PitStop.Entidades.DTOs.Mantenimiento;

namespace PitStop.API.Controllers;

// esta clase es un controlador de API que maneja las solicitudes relacionadas con alertas en el sistema PitStop.
// Está decorada con atributos que definen su comportamiento y restricciones de acceso.

[ApiController, Route("api/alertas")]
[Authorize(Roles = "Administrador,Recepcionista,Mecánico,Cliente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]

// La clase AlertasController es un controlador de API que maneja las solicitudes relacionadas con alertas en el sistema PitStop.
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
// Aqui se define el método Consultar, que maneja las solicitudes GET a la ruta "api/alertas".
// Este método permite consultar alertas en función de varios parámetros opcionales, como el ID del vehículo, el ID del cliente y el estado de la alerta.
// El método también verifica la identidad del usuario a través de un token y devuelve los resultados de la consulta en formato JSON.