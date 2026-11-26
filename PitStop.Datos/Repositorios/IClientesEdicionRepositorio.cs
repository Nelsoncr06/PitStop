using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

// Define las operaciones de edición e inactivación de fichas de clientes.
namespace PitStop.Datos.Repositorios;

public interface IClientesEdicionRepositorio
{
    // Usa id para identificar la ficha y autorId para identificar a quien realiza el cambio.
    Task<ClienteConsulta> EditarAsync(
        int id,
        EditarClienteSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Si la ficha está activa, la marca como inactiva y registra el cambio en la bitácora.
    Task InactivarAsync(int id, int autorId, CancellationToken ct = default);
}