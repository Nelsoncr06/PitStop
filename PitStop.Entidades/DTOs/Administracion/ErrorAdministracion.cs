using System;

namespace PitStop.Entidades.DTOs.Administracion;

public enum MotivoAdministracion { DatosInvalidos, NoEncontrado, Conflicto, SinPermiso }

// Solo se construye con mensajes destinados al cliente, nunca con mensajes de SQL o Identity.
public sealed class ErrorAdministracion(MotivoAdministracion motivo, string mensaje) : Exception(mensaje)
{
    public MotivoAdministracion Motivo { get; } = motivo;
}
