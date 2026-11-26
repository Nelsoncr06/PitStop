using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Entidades.DTOs.Reportes;
using PitStop.LogicaNegocio.Reportes;

// Expone los reportes de órdenes, reparaciones, ingresos y facturas pendientes.
namespace PitStop.API.Controllers;

[ApiController, Route("api/reportes")]
[Authorize(Roles = "Administrador,Recepcionista")]
// Evita que las respuestas de los reportes se almacenen en caché.
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(typeof(ValidationProblemDetails), 400)]
[ProducesResponseType(401), ProducesResponseType(403)]
public sealed class ReportesController(ServicioReportes servicio) : ControllerBase
{
    // Todas las acciones leen los filtros de la URL y pasan al servicio la señal de cancelación.
    // Devuelve el resumen de órdenes agrupadas por estado.
    [HttpGet("ordenes")]
    public Task<OrdenesPorEstado[]> Ordenes([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.OrdenesAsync(filtro, ct);

    // Consulta las reparaciones más frecuentes según el filtro recibido.
    [HttpGet("reparaciones")]
    public Task<ReparacionFrecuente[]> Reparaciones([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.ReparacionesAsync(filtro, ct);

    // El reporte facturado se basa en los montos de las facturas emitidas.
    [HttpGet("ingresos-facturados")]
    public Task<IngresoReporte> Facturados([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.FacturadosAsync(filtro, ct);

    // El reporte pagado se basa en los montos de los pagos registrados.
    [HttpGet("ingresos-pagados")]
    public Task<IngresoReporte> Pagados([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.PagadosAsync(filtro, ct);

    // Lista las facturas pendientes de pago que coinciden con el filtro.
    [HttpGet("facturas-pendientes")]
    public Task<FacturaPendienteReporte[]> Pendientes([FromQuery] FiltroReportes filtro, CancellationToken ct) =>
        servicio.PendientesAsync(filtro, ct);
}