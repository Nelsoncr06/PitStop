using System;

namespace PitStop.Entidades.DTOs.Clientes;

public enum MotivoErrorClientes { DatosInvalidos, SinPermiso, Conflicto, NoEncontrado }

// Los mensajes de esta excepción son públicos. Los detalles de SQL se conservan en el servidor.
public sealed class ErrorClientes(MotivoErrorClientes motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorClientes Motivo { get; } = motivo;
}
