using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Clientes;

// Prepara y valida los datos para registrar una ficha de cliente.
// se comunica con el repositorio de creación de clientes para persistir los datos en la base de datos.
namespace PitStop.LogicaNegocio.Clientes;

public sealed class ServicioCreacionClientes(IClientesCreacionRepositorio repositorio) : IServicioCreacionClientes
{
    public Task<ClienteConsulta> CrearAsync(
        CrearClienteSolicitud solicitud,
        int autorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        if (autorId <= 0)
            throw new ErrorClientes(MotivoErrorClientes.SinPermiso, "Se requiere un usuario autorizado.");

        // Recorta los campos de texto indicados y convierte una dirección vacía o en blanco a null.
        var datos = new CrearClienteSolicitud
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

        return repositorio.CrearAsync(datos, autorId, cancellationToken);
    }
}