using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace PitStop.Entidades.DTOs.Ordenes;

// se usa para consultar el historial de órdenes de un vehículo, sin incluir facturas ni datos del dueño actual.
// se combina con la clase OrdenConsulta para devolver el detalle técnico de M3.
public sealed class ConsultaHistorialSolicitud : IValidatableObject
{
    public DateOnly? FechaDesde { get; set; }
    public DateOnly? FechaHasta { get; set; }
    [Range(1, int.MaxValue)] public int Pagina { get; set; } = 1;
    [Range(1, 100)] public int TamanoPagina { get; set; } = 20;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (FechaDesde.HasValue && FechaHasta.HasValue && FechaDesde.Value > FechaHasta.Value)
            yield return new ValidationResult("La fecha inicial debe ser menor o igual a la final.",
                new[] { nameof(FechaDesde), nameof(FechaHasta) });
    }
}

public sealed class PaginaHistorial
{
    public int VehiculoId { get; init; }
    // Reutiliza el detalle técnico de M3; no contiene facturas ni datos del dueño actual.
    public IReadOnlyList<OrdenConsulta> Elementos { get; init; } = Array.Empty<OrdenConsulta>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}
