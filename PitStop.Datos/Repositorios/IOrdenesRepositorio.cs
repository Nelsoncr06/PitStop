using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Ordenes;

// Define las operaciones de consulta y gestión de órdenes de trabajo.
namespace PitStop.Datos.Repositorios;

public interface IOrdenesRepositorio
{
    // Crea una orden con los datos de la solicitud e identifica a su autor.
    Task<OrdenConsulta> CrearAsync(
        CrearOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Consulta una orden por ID según la identidad y el rol del usuario.
    Task<OrdenConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    // Aplica los filtros de la solicitud y devuelve una página de las órdenes visibles.
    Task<PaginaOrdenes> ListarAsync(
        ConsultaOrdenesSolicitud solicitud,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    // Devuelve el historial paginado del vehículo según los filtros y el acceso del usuario.
    Task<PaginaHistorial> HistorialAsync(
        int vehiculoId,
        ConsultaHistorialSolicitud solicitud,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    // Asigna a la orden el mecánico indicado en la solicitud.
    Task<OrdenConsulta> AsignarAsync(
        int id,
        AsignarMecanicoSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Aplica el cambio de estado solicitado y devuelve la orden actualizada.
    Task<OrdenConsulta> CambiarEstadoAsync(
        int id,
        CambiarEstadoOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Guarda el diagnóstico de la orden y devuelve la orden actualizada.
    Task<OrdenConsulta> GuardarDiagnosticoAsync(
        int id,
        GuardarDiagnosticoSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Agrega una línea a la orden con los datos de la solicitud.
    Task<OrdenConsulta> CrearLineaAsync(
        int id,
        GuardarLineaOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Usa id para identificar la orden y lineaId para identificar la línea que se edita.
    Task<OrdenConsulta> EditarLineaAsync(
        int id,
        int lineaId,
        GuardarLineaOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);
}