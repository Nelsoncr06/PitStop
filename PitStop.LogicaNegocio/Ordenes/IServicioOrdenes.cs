using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Ordenes;

namespace PitStop.LogicaNegocio.Ordenes;

public interface IServicioOrdenes
{
    Task<OrdenConsulta> CrearAsync(CrearOrdenSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task<OrdenConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default);
    Task<PaginaOrdenes> ListarAsync(ConsultaOrdenesSolicitud solicitud, int usuarioId, string rol, CancellationToken ct = default);
    Task<PaginaHistorial> HistorialAsync(int vehiculoId, ConsultaHistorialSolicitud solicitud, int usuarioId, string rol, CancellationToken ct = default);
    Task<OrdenConsulta> AsignarAsync(int id, AsignarMecanicoSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task<OrdenConsulta> CambiarEstadoAsync(int id, CambiarEstadoOrdenSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task<OrdenConsulta> GuardarDiagnosticoAsync(int id, GuardarDiagnosticoSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task<OrdenConsulta> CrearLineaAsync(int id, GuardarLineaOrdenSolicitud solicitud, int autorId, CancellationToken ct = default);
    Task<OrdenConsulta> EditarLineaAsync(int id, int lineaId, GuardarLineaOrdenSolicitud solicitud, int autorId, CancellationToken ct = default);
}
