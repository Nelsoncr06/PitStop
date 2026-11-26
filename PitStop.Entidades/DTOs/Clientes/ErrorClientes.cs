using System;

// se utiliza para encapsular los errores de la API de clientes.
// Se puede usar para devolver errores al cliente de manera consistente y controlada.
// Es utilizado en los controladores de la API para manejar errores específicos relacionados con clientes.
namespace PitStop.Entidades.DTOs.Clientes;

public enum MotivoErrorClientes { DatosInvalidos, SinPermiso, Conflicto, NoEncontrado }

// Los mensajes de esta excepción son públicos. Los detalles de SQL se conservan en el servidor.
public sealed class ErrorClientes(MotivoErrorClientes motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorClientes Motivo { get; } = motivo;
}
