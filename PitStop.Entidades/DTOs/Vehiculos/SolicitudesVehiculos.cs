using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

// Define las solicitudes para registrar, editar, transferir y consultar vehículos.
namespace PitStop.Entidades.DTOs.Vehiculos;

// La edición no acepta ClienteId: el cambio de dueño tiene su operación explícita.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class EditarVehiculoSolicitud
{
    [Required, StringLength(20)]
    public string Placa { get; set; } = string.Empty;

    [Required]
    public string Marca { get; set; } = string.Empty;

    [Required]
    public string Modelo { get; set; } = string.Empty;

    [Required, Range(1950, int.MaxValue)]
    public int? Anio { get; set; }

    [Required]
    public string Color { get; set; } = string.Empty;

    [Required]
    public string Combustible { get; set; } = string.Empty;

    public string? Vin { get; set; }

    [Required, Range(0, int.MaxValue)]
    public int? KilometrajeActual { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CrearVehiculoSolicitud : EditarVehiculoSolicitud
{
    // Identifica al cliente que quedará como propietario al registrar el vehículo.
    [Required, Range(1, int.MaxValue)]
    public int? ClienteId { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class TransferirVehiculoSolicitud
{
    // Identifica al nuevo propietario.
    [Required, Range(1, int.MaxValue)]
    public int? ClienteId { get; set; }
}

// Reúne los filtros y los parámetros de paginación del listado.
public sealed class ConsultaVehiculosSolicitud
{
    public string? Buscar { get; set; }

    [Range(1, int.MaxValue)]
    public int? ClienteId { get; set; }

    public bool? Activo { get; set; }

    [Range(1, int.MaxValue)]
    public int Pagina { get; set; } = 1;

    [Range(1, 100)]
    public int TamanoPagina { get; set; } = 20;
}