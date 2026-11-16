using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using PitStop.Entidades.DTOs.Ordenes;

namespace PitStop.Entidades.DTOs.Facturacion;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RegistrarPagoSolicitud : IValidatableObject
{
    [Required, RegularExpression(@"\A(Efectivo|Tarjeta|Transferencia)\z")]
    public string Metodo { get; init; } = string.Empty;
    [Required]
    public decimal? Monto { get; init; }
    public string? Referencia { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Monto is decimal monto && (monto < 0 || monto > ReglasOrdenes.MaximoDecimal || decimal.Round(monto, 2) != monto))
            yield return new ValidationResult("El monto debe ser no negativo y admitir hasta dos decimales.", new[] { nameof(Monto) });
        if (Metodo is "Tarjeta" or "Transferencia" && string.IsNullOrWhiteSpace(Referencia))
            yield return new ValidationResult("Tarjeta y transferencia requieren una referencia.", new[] { nameof(Referencia) });
    }
}

public sealed record PagoRegistrado(int Id, int FacturaId, string NumeroFactura, string EstadoFactura,
    string Metodo, decimal Monto, string? Referencia, DateTime FechaPago, int RegistradoPorId,
    int? EnvioCorreoId, string? EstadoEnvio);
