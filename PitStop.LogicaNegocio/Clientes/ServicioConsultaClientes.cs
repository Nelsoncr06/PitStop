using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.LogicaNegocio.Clientes;
// Servicio de consulta de clientes para la autenticación de PitStop
// Implementa IServicioConsultaClientes y utiliza IClientesConsultaRepositorio para acceder a los datos de clientes.

public sealed class ServicioConsultaClientes(IClientesConsultaRepositorio repositorio) : IServicioConsultaClientes
{
    private static void ValidarIdentidad(int usuarioId, string rol)
    {
        if (usuarioId <= 0 || rol is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
            throw new ErrorClientes(MotivoErrorClientes.SinPermiso, "Se requiere una identidad válida.");
    }

    public Task<ClienteConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidarIdentidad(usuarioId, rol);
        if (id <= 0)
            throw new ErrorClientes(MotivoErrorClientes.DatosInvalidos, "El identificador debe ser positivo.");
        return repositorio.ObtenerAsync(id, usuarioId, rol, cancellationToken);
    }
    // Lista clientes según los criterios de búsqueda proporcionados en la solicitud de consulta.
    public Task<PaginaClientes> ListarAsync(ConsultaClientesSolicitud consulta, int usuarioId, string rol, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        cancellationToken.ThrowIfCancellationRequested();
        ValidarIdentidad(usuarioId, rol);
        var datos = new ConsultaClientesSolicitud
        {
            Buscar = consulta.Buscar?.Trim(), Activo = consulta.Activo,
            Pagina = consulta.Pagina, TamanoPagina = consulta.TamanoPagina
        };
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, validateAllProperties: true))
            throw new ErrorClientes(MotivoErrorClientes.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));
        return repositorio.ListarAsync(datos, usuarioId, rol, cancellationToken);
    }
}
