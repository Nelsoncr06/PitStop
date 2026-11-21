using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Vehiculos;

// Define las operaciones para gestionar y consultar las fichas de vehículos.
// esta clase es utilizada por el controlador de la API y por los servicios de integración con otros sistemas.
// su función es garantizar que las operaciones de negocio se realicen de manera consistente y segura,
// aplicando las reglas de negocio definidas para los vehículos.
namespace PitStop.LogicaNegocio.Vehiculos;

public interface IServicioVehiculos
{
    Task<VehiculoConsulta> CrearAsync(
        CrearVehiculoSolicitud s,
        int autorId,
        CancellationToken ct = default);

    Task<VehiculoConsulta> EditarAsync(
        int id,
        EditarVehiculoSolicitud s,
        int autorId,
        CancellationToken ct = default);

    // Marca la ficha como inactiva y conserva su historial.
    Task InactivarAsync(int id, int autorId, CancellationToken ct = default);

    // Cambia el propietario del vehículo al cliente indicado en la solicitud.
    Task<VehiculoConsulta> TransferirAsync(
        int id,
        TransferirVehiculoSolicitud s,
        int autorId,
        CancellationToken ct = default);

    // Usa el identificador y el rol del solicitante para determinar qué fichas puede consultar.
    Task<VehiculoConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    Task<PaginaVehiculos> ListarAsync(
        ConsultaVehiculosSolicitud s,
        int usuarioId,
        string rol,
        CancellationToken ct = default);
}