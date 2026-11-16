using System;

namespace PitStop.Entidades.DTOs.Mantenimiento;

public sealed class AlertaConsulta
{
    public int Id { get; init; }
    public int VehiculoId { get; init; }
    public int TipoServicioId { get; init; }
    public string Servicio { get; init; } = string.Empty;
    public string Estado { get; init; } = string.Empty;
    public int? KmVencimiento { get; init; }
    public DateTime? FechaVencimiento { get; init; }
}
