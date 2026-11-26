using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

// Define los datos para consultar, reenviar y anular facturas.
// esta clase es utilizada por el controlador de facturas y por el servicio de facturación.
namespace PitStop.Entidades.DTOs.Facturacion;

// Resume los datos de una factura para el listado.
public sealed record FilaFactura(
    int Id,
    string Numero,
    int OrdenId,
    int ClienteId,
    DateTime FechaEmision,
    string Estado,
    decimal Total);

// Incluye los importes, las líneas y el estado del último envío.
public sealed record DetalleFactura(
    FilaFactura Factura,
    CabeceraEmision? Cabecera,
    decimal Subtotal,
    decimal PorcentajeIva,
    decimal MontoIva,
    IReadOnlyList<LineaFacturaEmitida> Lineas,
    string? MotivoAnulacion,
    string? EstadoUltimoEnvio,
    int? FacturaSustituidaId,
    int? PagoReconocidoId);

// Reúne los filtros y los parámetros de paginación del listado.
public sealed class FiltroFacturas : IValidatableObject
{
    public string? Numero { get; init; }

    [Range(1, int.MaxValue)]
    public int? ClienteId { get; init; }

    [RegularExpression("^(Pendiente|Pagada|Anulada)$")]
    public string? Estado { get; init; }

    public DateOnly? FechaDesde { get; init; }
    public DateOnly? FechaHasta { get; init; }

    [Range(1, int.MaxValue)]
    public int Pagina { get; init; } = 1;

    [Range(1, 100)]
    public int TamanoPagina { get; init; } = 20;

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        // Comprueba que la fecha inicial sea anterior o igual a la final.
        if (FechaDesde > FechaHasta)
            yield return new ValidationResult("La fecha inicial supera la final.");
    }
}

// Devuelve las facturas de la página y el total de registros.
public sealed record PaginaFacturas(
    int Pagina,
    int TamanoPagina,
    int TotalRegistros,
    FilaFactura[] Elementos);

// Permite indicar un correo de destino para el reenvío.
public sealed class ReenviarFacturaSolicitud
{
    [EmailAddress, StringLength(256)]
    public string? Destino { get; init; }
}

// Exige un motivo de al menos diez caracteres para anular la factura.
public sealed class AnularFacturaSolicitud
{
    [Required, MinLength(10)]
    public string Motivo { get; init; } = "";
}