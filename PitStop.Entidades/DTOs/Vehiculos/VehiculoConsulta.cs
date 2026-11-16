using System;
using System.Collections.Generic;

namespace PitStop.Entidades.DTOs.Vehiculos;
// La edición no acepta ClienteId: el cambio de dueño tiene su operación explícita.
// La consulta de vehículos no incluye el ClienteId: se filtra por la relación con el cliente.

public sealed class VehiculoConsulta
{
    public int Id { get; init; }
    public string Placa { get; init; } = string.Empty;
    public string Marca { get; init; } = string.Empty;
    public string Modelo { get; init; } = string.Empty;
    public int Anio { get; init; }
    public string Color { get; init; } = string.Empty;
    public string Combustible { get; init; } = string.Empty;
    public string? Vin { get; init; }
    public int KilometrajeActual { get; init; }
    public int ClienteId { get; init; }
    public bool Activo { get; init; }
}

public sealed class PaginaVehiculos
{
    public IReadOnlyList<VehiculoConsulta> Elementos { get; init; } = Array.Empty<VehiculoConsulta>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}

public enum MotivoErrorVehiculos { DatosInvalidos, SinPermiso, NoEncontrado, Conflicto }

public sealed class ErrorVehiculos(MotivoErrorVehiculos motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorVehiculos Motivo { get; } = motivo;
}
