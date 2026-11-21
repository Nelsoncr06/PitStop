using System;
using System.Collections.Generic;

// Define los resultados de consulta y los errores del módulo de vehículos.
// se comunica con el módulo de clientes para validar la existencia del propietario al registrar o transferir un vehículo.
namespace PitStop.Entidades.DTOs.Vehiculos;

// Incluye el identificador del cliente asociado al vehículo.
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

// Devuelve los vehículos de la página y los totales de la consulta.
public sealed class PaginaVehiculos
{
    public IReadOnlyList<VehiculoConsulta> Elementos { get; init; } = Array.Empty<VehiculoConsulta>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}
// Enumera los motivos de error que pueden ocurrir al registrar, editar, transferir o consultar vehículos.
public enum MotivoErrorVehiculos
{
    DatosInvalidos,
    SinPermiso,
    NoEncontrado,
    Conflicto
}

// Conserva el motivo del error junto con su mensaje.
public sealed class ErrorVehiculos(MotivoErrorVehiculos motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorVehiculos Motivo { get; } = motivo;
}