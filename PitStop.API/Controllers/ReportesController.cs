using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Entidades.DTOs.Reportes;
using PitStop.LogicaNegocio.Reportes;

namespace PitStop.API.Controllers;

[ApiController, Route("api/reportes")]
[Authorize(Roles = "Administrador,Recepcionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(typeof(ValidationProblemDetails), 400)]
[ProducesResponseType(401), ProducesResponseType(403)]
public sealed class ReportesController(ServicioReportes servicio) : ControllerBase
{
    [HttpGet("ordenes")]
    public Task<OrdenesPorEstado[]> Ordenes([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.OrdenesAsync(filtro, ct);

    [HttpGet("reparaciones")]
    public Task<ReparacionFrecuente[]> Reparaciones([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.ReparacionesAsync(filtro, ct);

    [HttpGet("ingresos-facturados")]
    public Task<IngresoReporte> Facturados([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.FacturadosAsync(filtro, ct);

    [HttpGet("ingresos-pagados")]
    public Task<IngresoReporte> Pagados([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.PagadosAsync(filtro, ct);

    [HttpGet("facturas-pendientes")]
    public Task<FacturaPendienteReporte[]> Pendientes([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.PendientesAsync(filtro, ct);
}
