using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PitStop.Entidades.DTOs.Catalogos;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CodigoObdSolicitud
{
    [Required, RegularExpression(@"\A[PpBbCcUu][0-9]{4}\z", ErrorMessage = "El código debe tener P, B, C o U y cuatro dígitos.")]
    public string Codigo { get; set; } = string.Empty;
    [Required]
    public string Descripcion { get; set; } = string.Empty;
    [Required]
    public string Sistema { get; set; } = string.Empty;
    [Required]
    public string CausasProbables { get; set; } = string.Empty;
    [Required, RegularExpression(@"\A(Baja|Media|Alta)\z")]
    public string Gravedad { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class TipoServicioSolicitud : IValidatableObject
{
    [Required, StringLength(150)]
    public string Nombre { get; set; } = string.Empty;
    [Required, RegularExpression(@"\A(Preventivo|Correctivo)\z")]
    public string Categoria { get; set; } = string.Empty;
    [Required]
    public decimal? PrecioBase { get; set; }
    [Range(1, int.MaxValue)]
    public int? IntervaloKm { get; set; }
    [Range(1, int.MaxValue)]
    public int? IntervaloMeses { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PrecioBase is decimal p)
        {
            if (p < 0 || p > 9999999999.99m)
                yield return new ValidationResult("El precio debe estar entre 0 y 9999999999.99.", new[] { nameof(PrecioBase) });
            else if (decimal.Round(p, 2) != p)
                yield return new ValidationResult("El precio admite hasta dos decimales.", new[] { nameof(PrecioBase) });
        }
        if (Categoria == "Preventivo" && IntervaloKm is null && IntervaloMeses is null)
            yield return new ValidationResult("Un servicio preventivo exige intervalo en kilómetros o meses.",
                new[] { nameof(IntervaloKm), nameof(IntervaloMeses) });
    }
}

public sealed class ConsultaCatalogoSolicitud
{
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Busqueda { get; set; }
    [Range(1, int.MaxValue)]
    public int Pagina { get; set; } = 1;
    [Range(1, 100)]
    public int TamanoPagina { get; set; } = 20;
}

public sealed class CodigoObdConsulta
{
    public int Id { get; init; }
    public string Codigo { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Sistema { get; init; } = string.Empty;
    public string CausasProbables { get; init; } = string.Empty;
    public string Gravedad { get; init; } = string.Empty;
    public bool Activo { get; init; }
}

public sealed class TipoServicioConsulta
{
    public int Id { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal PrecioBase { get; init; }
    public int? IntervaloKm { get; init; }
    public int? IntervaloMeses { get; init; }
    public bool Activo { get; init; }
}

public sealed class PaginaCatalogo<T>
{
    public IReadOnlyList<T> Elementos { get; init; } = Array.Empty<T>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}

public sealed class ResultadoInicializacionObd
{
    public int CodigosCreados { get; init; }
    public int CodigosExistentes { get; init; }
}

public enum MotivoErrorCatalogos { DatosInvalidos, SinPermiso, NoEncontrado, Conflicto }
public sealed class ErrorCatalogos(MotivoErrorCatalogos motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorCatalogos Motivo { get; } = motivo;
}
