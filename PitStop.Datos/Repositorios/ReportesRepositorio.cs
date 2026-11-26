using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Reportes;

// Consulta los datos para los reportes de órdenes y facturación.
namespace PitStop.Datos.Repositorios;

public sealed class ReportesRepositorio(PitStopDbContext db)
{
    // Agrupa las órdenes por estado según su fecha de creación.
    public Task<OrdenesPorEstado[]> OrdenesAsync(DateTime desde, DateTime? fin, CancellationToken ct) =>
        db.OrdenesTrabajo.AsNoTracking()
            .Where(o => o.FechaCreacion >= desde && (!fin.HasValue || o.FechaCreacion < fin))
            .GroupBy(o => o.Estado).OrderBy(g => g.Key)
            .Select(g => new OrdenesPorEstado(g.Key, g.LongCount())).ToArrayAsync(ct);

    // Cuenta las órdenes entregadas que incluyen cada tipo de reparación.
    public Task<ReparacionFrecuente[]> ReparacionesAsync(DateTime desde, DateTime? fin, CancellationToken ct) =>
        db.Database.SqlQuery<ReparacionFrecuente>($"""
            SELECT r.TipoServicioId, r.Servicio, COUNT_BIG(*) AS Ordenes
            FROM (
                SELECT DISTINCT o.Id, l.TipoServicioId, COALESCE(t.Nombre, LTRIM(RTRIM(l.Descripcion))) AS Servicio
                FROM dbo.OrdenesTrabajo AS o
                JOIN dbo.OrdenesDetalle AS l ON l.OrdenId = o.Id
                LEFT JOIN dbo.TiposServicio AS t ON t.Id = l.TipoServicioId
                WHERE o.Estado = N'Entregada' AND l.Tipo = N'Servicio'
                    AND o.FechaEntrega >= {desde} AND ({fin} IS NULL OR o.FechaEntrega < {fin})
            ) AS r
            GROUP BY r.TipoServicioId, r.Servicio
            """).OrderByDescending(r => r.Ordenes).ThenBy(r => r.Servicio).ThenBy(r => r.TipoServicioId)
            .ToArrayAsync(ct);

    // Suma el total de las facturas pagadas y pendientes según su fecha de emisión.
    public Task<IngresoReporte> FacturadosAsync(DateTime desde, DateTime? fin, CancellationToken ct) =>
        db.Database.SqlQuery<IngresoReporte>($"""
            SELECT COUNT_BIG(*) AS Cantidad, COALESCE(SUM(Total), 0) AS Monto
            FROM dbo.Facturas
            WHERE Estado IN (N'Pagada', N'Pendiente') AND FechaEmision >= {desde} AND ({fin} IS NULL OR FechaEmision < {fin})
            """).SingleAsync(ct);

    // Cuenta los pagos y suma sus montos según la fecha de pago.
    public Task<IngresoReporte> PagadosAsync(DateTime desde, DateTime? fin, CancellationToken ct) =>
        db.Database.SqlQuery<IngresoReporte>($"""
            SELECT COUNT_BIG(*) AS Cantidad, COALESCE(SUM(Monto), 0) AS Monto
            FROM dbo.Pagos
            WHERE FechaPago >= {desde} AND ({fin} IS NULL OR FechaPago < {fin})
            """).SingleAsync(ct);

    // Lista las facturas pendientes por fecha de emisión e identificador.
    public Task<FacturaPendienteReporte[]> PendientesAsync(DateTime desde, DateTime? fin, CancellationToken ct) =>
        db.Facturas.AsNoTracking()
            .Where(f => f.Estado == "Pendiente" && f.FechaEmision >= desde && (!fin.HasValue || f.FechaEmision < fin))
            .OrderBy(f => f.FechaEmision).ThenBy(f => f.Id)
            .Select(f => new FacturaPendienteReporte(f.Id, f.Numero, f.OrdenId,
                DateTime.SpecifyKind(f.FechaEmision, DateTimeKind.Utc), f.Total)).ToArrayAsync(ct);
}
