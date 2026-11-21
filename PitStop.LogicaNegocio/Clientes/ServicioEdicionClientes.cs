using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Clientes;

// Valida las solicitudes de edición e inactivación de fichas de clientes.
// se comunica con el repositorio de edición de clientes para persistir los cambios en la base de datos.
namespace PitStop.LogicaNegocio.Clientes;

public sealed class ServicioEdicionClientes(IClientesEdicionRepositorio repositorio) : IServicioEdicionClientes
{
    public Task<ClienteConsulta> EditarAsync(
        int id,
        EditarClienteSolicitud solicitud,
        int autorId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ValidarIdentificadores(id, autorId);
        ct.ThrowIfCancellationRequested();

        // Recorta la identificación, el nombre y el correo, y trata la dirección en blanco como null.
        var datos = new EditarClienteSolicitud
        {
            Identificacion = solicitud.Identificacion?.Trim() ?? string.Empty,
            Nombre = solicitud.Nombre?.Trim() ?? string.Empty,
            Telefono = solicitud.Telefono,
            Correo = solicitud.Correo?.Trim() ?? string.Empty,
            Direccion = string.IsNullOrWhiteSpace(solicitud.Direccion) ? null : solicitud.Direccion.Trim(),
            UsuarioId = solicitud.UsuarioId
        };

        // Reúne los mensajes de validación en un solo error del módulo de clientes.
        var errores = new List<ValidationResult>();

        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, validateAllProperties: true))
            throw new ErrorClientes(
                MotivoErrorClientes.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));

        return repositorio.EditarAsync(id, datos, autorId, ct);
    }

    public Task InactivarAsync(int id, int autorId, CancellationToken ct = default)
    {
        ValidarIdentificadores(id, autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.InactivarAsync(id, autorId, ct);
    }
    // Valida que los identificadores de cliente y autor sean positivos y que el autor tenga permiso para realizar la acción.
    private static void ValidarIdentificadores(int id, int autorId)
    {
        if (autorId <= 0)
            throw new ErrorClientes(MotivoErrorClientes.SinPermiso, "Se requiere una identidad válida.");

        if (id <= 0)
            throw new ErrorClientes(MotivoErrorClientes.DatosInvalidos, "El identificador debe ser positivo.");
    }
}