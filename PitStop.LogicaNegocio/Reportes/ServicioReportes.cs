using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Reportes;

// Convierte el período solicitado en el rango UTC que usa el repositorio de reportes.
namespace PitStop.LogicaNegocio.Reportes;

public sealed class ServicioReportes(ReportesRepositorio reportes)
{
    // Selecciona el identificador de la zona horaria del taller según el sistema operativo.
    private static readonly TimeZoneInfo ZonaTaller = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Central America Standard Time" : "America/Costa_Rica");

    private static Task<T> Consultar<T>(
        FiltroReportes filtro,
        Func<DateTime, DateTime?, CancellationToken, Task<T>> consulta,
        CancellationToken ct)
    {
        var inicioLocal = filtro.FechaDesde!.Value.ToDateTime(TimeOnly.MinValue);
        var ultimoDia = filtro.FechaHasta!.Value;

        // Usa la medianoche del día siguiente como límite exclusivo para incluir todo el último día.
        // Si se selecciona la fecha máxima, usa null como límite superior.
        DateTime? fin = ultimoDia == DateOnly.MaxValue
            ? null
            : TimeZoneInfo.ConvertTimeToUtc(ultimoDia.AddDays(1).ToDateTime(TimeOnly.MinValue), ZonaTaller);

        return consulta(
            TimeZoneInfo.ConvertTimeToUtc(inicioLocal, ZonaTaller),
            fin,
            ct);
    }

    // Convierte el período solicitado en el rango UTC que usa el repositorio de reportes y llama a la función de consulta.
    public Task<OrdenesPorEstado[]> OrdenesAsync(FiltroReportes filtro, CancellationToken ct) =>
        Consultar<OrdenesPorEstado[]>(filtro, reportes.OrdenesAsync, ct);

    public Task<ReparacionFrecuente[]> ReparacionesAsync(FiltroReportes filtro, CancellationToken ct) =>
        Consultar<ReparacionFrecuente[]>(filtro, reportes.ReparacionesAsync, ct);

    public Task<IngresoReporte> FacturadosAsync(FiltroReportes filtro, CancellationToken ct) =>
        Consultar<IngresoReporte>(filtro, reportes.FacturadosAsync, ct);

    public Task<IngresoReporte> PagadosAsync(FiltroReportes filtro, CancellationToken ct) =>
        Consultar<IngresoReporte>(filtro, reportes.PagadosAsync, ct);

    public Task<FacturaPendienteReporte[]> PendientesAsync(FiltroReportes filtro, CancellationToken ct) =>
        Consultar<FacturaPendienteReporte[]>(filtro, reportes.PendientesAsync, ct);
}