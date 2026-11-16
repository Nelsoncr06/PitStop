using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.LogicaNegocio.Clientes;

public interface IServicioEdicionClientes
{
    Task<ClienteConsulta> EditarAsync(int id, EditarClienteSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task InactivarAsync(int id, int autorId, CancellationToken ct = default);
}
