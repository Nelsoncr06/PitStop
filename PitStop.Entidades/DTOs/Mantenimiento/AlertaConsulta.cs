using System;

// Define la consulta de alertas de mantenimiento para un vehículo.
// se comunica con el front-end para mostrar la información de alertas de mantenimiento.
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
