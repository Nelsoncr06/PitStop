using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.LogicaNegocio.Clientes;

public sealed class ServicioCreacionClientes(IClientesCreacionRepositorio repositorio) : IServicioCreacionClientes
{
    public Task<ClienteConsulta> CrearAsync(CrearClienteSolicitud solicitud, int autorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();
        if (autorId <= 0)
            throw new ErrorClientes(MotivoErrorClientes.SinPermiso, "Se requiere un usuario autorizado.");

        var datos = new CrearClienteSolicitud
        {
            Identificacion = solicitud.Identificacion?.Trim() ?? string.Empty,
            Nombre = solicitud.Nombre?.Trim() ?? string.Empty,
            Telefono = solicitud.Telefono,
            Correo = solicitud.Correo?.Trim() ?? string.Empty,
            Direccion = string.IsNullOrWhiteSpace(solicitud.Direccion) ? null : solicitud.Direccion.Trim(),
            UsuarioId = solicitud.UsuarioId
        };
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, validateAllProperties: true))
            throw new ErrorClientes(MotivoErrorClientes.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));
        return repositorio.CrearAsync(datos, autorId, cancellationToken);
    }
}
