using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

// Define el filtro de fechas y los resultados de los reportes de PitStop.
namespace PitStop.Entidades.DTOs.Reportes;

public sealed class FiltroReportes : IValidatableObject
{
    [Required]
    public DateOnly? FechaDesde { get; init; }

    [Required]
    public DateOnly? FechaHasta { get; init; }

    // Comprueba el orden de las fechas y limita el período inclusivo a doce meses.
    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (FechaDesde is not DateOnly desde || FechaHasta is not DateOnly hasta)
            yield break;

        if (hasta < desde)
            yield return new ValidationResult("La fecha inicial supera la final.");
        else if (desde.Year < 9999 && hasta >= desde.AddYears(1))
            yield return new ValidationResult("El período inclusivo supera doce meses.");
    }
}

public sealed record OrdenesPorEstado(string Estado, long Cantidad);

public sealed record ReparacionFrecuente(int? TipoServicioId, string Servicio, long Ordenes);

// Resume la cantidad y el monto total de lo facturado o de lo pagado.
public sealed record IngresoReporte(long Cantidad, decimal Monto);

public sealed record FacturaPendienteReporte(
    int Id,
    string Numero,
    int OrdenId,
    DateTime FechaEmisionUtc,
    decimal Total);