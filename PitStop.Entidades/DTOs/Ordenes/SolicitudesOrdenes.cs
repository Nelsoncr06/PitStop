using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json.Serialization;

// Define las solicitudes y validaciones para gestionar y consultar órdenes de trabajo.
// se comunican con el servicio de órdenes y se usan en los controladores de la API.
namespace PitStop.Entidades.DTOs.Ordenes;

// Requiere un identificador positivo para asignar el mecánico.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AsignarMecanicoSolicitud
{
    [Required, Range(1, int.MaxValue)]
    public int? MecanicoId { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CambiarEstadoOrdenSolicitud : IValidatableObject
{
    [Required]
    public string Estado { get; set; } = string.Empty;

    public string? MotivoCancelacion { get; set; }

    // Valida el estado solicitado y exige un motivo solo para Cancelada.
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!ReglasOrdenes.EstadoValido(Estado?.Trim() ?? string.Empty))
            yield return new ValidationResult(
                "El estado no es válido.",
                new[] { nameof(Estado) });

        if (Estado?.Trim() == ReglasOrdenes.Cancelada && string.IsNullOrWhiteSpace(MotivoCancelacion))
            yield return new ValidationResult(
                "Indica el motivo de cancelación.",
                new[] { nameof(MotivoCancelacion) });

        if (Estado?.Trim() != ReglasOrdenes.Cancelada && !string.IsNullOrWhiteSpace(MotivoCancelacion))
            yield return new ValidationResult(
                "El motivo de cancelación solo corresponde a Cancelada.",
                new[] { nameof(MotivoCancelacion) });
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GuardarDiagnosticoSolicitud : IValidatableObject
{
    public string? Observaciones { get; set; }

    // Agrega asociaciones; las anteriores se conservan por RN-16.
    public List<int>? CodigosObdIds { get; set; } = new();

    // Admite una lista vacía y verifica que los identificadores enviados sean positivos y únicos.
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (CodigosObdIds is null ||
            CodigosObdIds.Any(id => id <= 0) ||
            CodigosObdIds.Distinct().Count() != CodigosObdIds.Count)
            yield return new ValidationResult(
                "Los códigos deben ser IDs positivos sin duplicados; usa [] si no agregas códigos.",
                new[] { nameof(CodigosObdIds) });
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GuardarLineaOrdenSolicitud : IValidatableObject
{
    [Required, RegularExpression(@"\A(Servicio|Repuesto)\z")]
    public string Tipo { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int? TipoServicioId { get; set; }

    [Required]
    public string Descripcion { get; set; } = string.Empty;

    [Required]
    public decimal? Cantidad { get; set; }

    [Required]
    public decimal? PrecioUnitario { get; set; }

    // Valida los valores decimales y reserva TipoServicioId para las líneas de servicio.
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Cantidad is decimal c &&
            (c <= 0 || c > ReglasOrdenes.MaximoDecimal || decimal.Round(c, 2) != c))
            yield return new ValidationResult(
                "Cantidad debe ser positiva y admitir DECIMAL(12,2).",
                new[] { nameof(Cantidad) });

        if (PrecioUnitario is decimal p &&
            (p < 0 || p > ReglasOrdenes.MaximoDecimal || decimal.Round(p, 2) != p))
            yield return new ValidationResult(
                "Precio debe ser no negativo y admitir DECIMAL(12,2).",
                new[] { nameof(PrecioUnitario) });

        if (Tipo == "Repuesto" && TipoServicioId.HasValue)
            yield return new ValidationResult(
                "TipoServicioId solo corresponde a líneas Servicio.",
                new[] { nameof(TipoServicioId) });
    }
}

// Reúne los filtros y los parámetros de paginación del listado de órdenes.
public sealed class ConsultaOrdenesSolicitud : IValidatableObject
{
    public string? Estado { get; set; }
    public DateOnly? FechaDesde { get; set; }
    public DateOnly? FechaHasta { get; set; }

    [Range(1, int.MaxValue)]
    public int? ClienteId { get; set; }

    [StringLength(20)]
    public string? Placa { get; set; }

    [Range(1, int.MaxValue)]
    public int? MecanicoId { get; set; }

    [Range(1, int.MaxValue)]
    public int Pagina { get; set; } = 1;

    [Range(1, 100)]
    public int TamanoPagina { get; set; } = 20;

    // Valida el estado solicitado y exige que la fecha inicial sea menor o igual a la final.
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!string.IsNullOrWhiteSpace(Estado) && !ReglasOrdenes.EstadoValido(Estado.Trim()))
            yield return new ValidationResult(
                "El estado no es válido.",
                new[] { nameof(Estado) });

        if (FechaDesde.HasValue && FechaHasta.HasValue && FechaDesde.Value > FechaHasta.Value)
            yield return new ValidationResult(
                "La fecha inicial debe ser menor o igual a la final.",
                new[] { nameof(FechaDesde), nameof(FechaHasta) });
    }
}