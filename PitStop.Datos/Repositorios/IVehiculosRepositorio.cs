using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Vehiculos;

// Define las operaciones de consulta y gestión de las fichas de vehículos.
namespace PitStop.Datos.Repositorios;

public interface IVehiculosRepositorio
{
    // Registra un vehículo con los datos de la solicitud e identifica a quien lo registra.
    Task<VehiculoConsulta> CrearAsync(
        CrearVehiculoSolicitud s,
        int autorId,
        CancellationToken ct = default);

    // Actualiza los datos de la ficha identificada por id.
    Task<VehiculoConsulta> EditarAsync(
        int id,
        EditarVehiculoSolicitud s,
        int autorId,
        CancellationToken ct = default);

    // Marca la ficha como inactiva y usa autorId para identificar a quien realiza el cambio.
    Task InactivarAsync(
        int id,
        int autorId,
        CancellationToken ct = default);

    // Transfiere el vehículo al cliente identificado por clienteId.
    Task<VehiculoConsulta> TransferirAsync(
        int id,
        int clienteId,
        int autorId,
        CancellationToken ct = default);

    // Consulta la ficha por ID según la identidad y el rol del usuario.
    Task<VehiculoConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    // Aplica los filtros de la solicitud y devuelve una página de los vehículos visibles.
    Task<PaginaVehiculos> ListarAsync(
        ConsultaVehiculosSolicitud s,
        int usuarioId,
        string rol,
        CancellationToken ct = default);
}