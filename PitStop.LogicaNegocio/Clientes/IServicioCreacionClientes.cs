using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.LogicaNegocio.Clientes;

public interface IServicioCreacionClientes
{
    Task<ClienteConsulta> CrearAsync(CrearClienteSolicitud solicitud, int autorId,
        CancellationToken cancellationToken = default);
}
