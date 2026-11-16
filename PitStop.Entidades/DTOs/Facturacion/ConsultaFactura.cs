using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace PitStop.Entidades.DTOs.Facturacion;

public sealed record FilaFactura(int Id, string Numero, int OrdenId, int ClienteId, DateTime FechaEmision,
    string Estado, decimal Total);
public sealed record DetalleFactura(FilaFactura Factura, CabeceraEmision? Cabecera, decimal Subtotal,
    decimal PorcentajeIva, decimal MontoIva, IReadOnlyList<LineaFacturaEmitida> Lineas, string? MotivoAnulacion,
    string? EstadoUltimoEnvio, int? FacturaSustituidaId, int? PagoReconocidoId);
public sealed class FiltroFacturas : IValidatableObject
{
    public string? Numero { get; init; }
    [Range(1,int.MaxValue)] public int? ClienteId { get; init; }
    [RegularExpression("^(Pendiente|Pagada|Anulada)$")] public string? Estado { get; init; }
    public DateOnly? FechaDesde { get; init; }
    public DateOnly? FechaHasta { get; init; }
    [Range(1,int.MaxValue)] public int Pagina { get; init; } = 1;
    [Range(1,100)] public int TamanoPagina { get; init; } = 20;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (FechaDesde > FechaHasta) yield return new ValidationResult("La fecha inicial supera la final.");
    }
}
public sealed record PaginaFacturas(int Pagina, int TamanoPagina, int TotalRegistros, FilaFactura[] Elementos);
public sealed class ReenviarFacturaSolicitud { [EmailAddress, StringLength(256)] public string? Destino { get; init; } }
public sealed class AnularFacturaSolicitud { [Required, MinLength(10)] public string Motivo { get; init; } = ""; }
