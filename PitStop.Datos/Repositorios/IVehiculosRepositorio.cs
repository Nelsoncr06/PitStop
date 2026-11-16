using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Vehiculos;

namespace PitStop.Datos.Repositorios;

public interface IVehiculosRepositorio
{
    Task<VehiculoConsulta> CrearAsync(CrearVehiculoSolicitud s, int autorId, CancellationToken ct = default);
    Task<VehiculoConsulta> EditarAsync(int id, EditarVehiculoSolicitud s, int autorId, CancellationToken ct = default);
    Task InactivarAsync(int id, int autorId, CancellationToken ct = default);
    Task<VehiculoConsulta> TransferirAsync(int id, int clienteId, int autorId, CancellationToken ct = default);
    Task<VehiculoConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default);
    Task<PaginaVehiculos> ListarAsync(ConsultaVehiculosSolicitud s, int usuarioId, string rol, CancellationToken ct = default);
}
