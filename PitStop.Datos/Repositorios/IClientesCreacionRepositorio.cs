using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.Datos.Repositorios;

public interface IClientesCreacionRepositorio
{
    Task<ClienteConsulta> CrearAsync(CrearClienteSolicitud solicitud, int autorId,
        CancellationToken cancellationToken = default);
}
