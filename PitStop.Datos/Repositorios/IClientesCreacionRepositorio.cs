using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

// Define el contrato para registrar clientes en PitStop.
namespace PitStop.Datos.Repositorios;

public interface IClientesCreacionRepositorio
{
    // Devuelve la ficha creada y usa autorId para validar el permiso y registrar el alta en la bitácora.
    Task<ClienteConsulta> CrearAsync(
        CrearClienteSolicitud solicitud,
        int autorId,
        CancellationToken cancellationToken = default);
}