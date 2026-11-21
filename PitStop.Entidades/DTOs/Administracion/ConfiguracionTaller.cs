using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Text.Json.Serialization;

namespace PitStop.Entidades.DTOs.Administracion;
// Solo se construye con mensajes destinados al cliente, nunca con mensajes de SQL o Identity.
// Se usa para devolver errores de validación de parámetros de administración.

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ParametrosSmtp : IValidatableObject
{
    [Required] public string Host { get; init; } = string.Empty;
    [Range(1, 65535)] public int Puerto { get; init; }
    [Required, EmailAddress] public string Remitente { get; init; } = string.Empty;

    // Validación adicional para asegurar que el host sea válido y que el remitente sea una sola dirección de correo válida.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Uri.CheckHostName(Host?.Trim()) == UriHostNameType.Unknown)
            yield return new ValidationResult("Indica un host SMTP válido, sin ruta ni puerto.",
                new[] { nameof(Host) });
        if (!MailAddress.TryCreate(Remitente, out var correo)
            || !string.Equals(correo.Address, Remitente?.Trim(), StringComparison.Ordinal)
            || Remitente!.IndexOfAny(['\r', '\n']) >= 0)
            yield return new ValidationResult("Indica una sola dirección de remitente válida.",
                new[] { nameof(Remitente) });
    }
}
// Se usa para actualizar la configuración del taller. Todos los parámetros son opcionales, pero al menos uno debe indicarse.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CambiarConfiguracionSolicitud : IValidatableObject
{
    public decimal? IvaPorcentaje { get; init; }
    public int? UmbralKm { get; init; }
    public int? UmbralDias { get; init; }
    public string? DatosTaller { get; init; }
    public ParametrosSmtp? Smtp { get; init; }

    // Validación adicional para asegurar que al menos un parámetro se indique y que los valores sean válidos.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (IvaPorcentaje is null && UmbralKm is null && UmbralDias is null
            && DatosTaller is null && Smtp is null)
            yield return new ValidationResult("Indica al menos un parámetro para actualizar.");
        if (IvaPorcentaje is decimal iva && (iva < 0 || iva > 100 || decimal.Round(iva, 2) != iva))
            yield return new ValidationResult("El IVA admite valores de 0 a 100 con hasta dos decimales.",
                new[] { nameof(IvaPorcentaje) });
        if (UmbralKm is < 0 || UmbralDias is < 0)
            yield return new ValidationResult("Los umbrales deben ser enteros mayores o iguales a cero.");
        if (DatosTaller is not null && string.IsNullOrWhiteSpace(DatosTaller))
            yield return new ValidationResult("Los datos del taller no pueden estar vacíos.",
                new[] { nameof(DatosTaller) });
    }
}

// Se usa para devolver la configuración del taller al cliente.
public sealed record ConfiguracionConsulta(decimal IvaPorcentaje, int UmbralKm, int UmbralDias,
    string? DatosTaller, ParametrosSmtp? Smtp);
