using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Ordenes;

// Define las operaciones del servicio de órdenes de trabajo.
namespace PitStop.LogicaNegocio.Ordenes;

public interface IServicioOrdenes
{
    Task<OrdenConsulta> CrearAsync(
        CrearOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Las consultas reciben el identificador y el rol del usuario que solicita los datos.
    Task<OrdenConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    Task<PaginaOrdenes> ListarAsync(
        ConsultaOrdenesSolicitud solicitud,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    Task<PaginaHistorial> HistorialAsync(
        int vehiculoId,
        ConsultaHistorialSolicitud solicitud,
        int usuarioId,
        string rol,
        CancellationToken ct = default);

    Task<OrdenConsulta> AsignarAsync(
        int id,
        AsignarMecanicoSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // La solicitud incluye el estado de destino y el motivo cuando se cancela la orden.
    Task<OrdenConsulta> CambiarEstadoAsync(
        int id,
        CambiarEstadoOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Guarda las observaciones y permite asociar códigos OBD a la orden.
    Task<OrdenConsulta> GuardarDiagnosticoAsync(
        int id,
        GuardarDiagnosticoSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    Task<OrdenConsulta> CrearLineaAsync(
        int id,
        GuardarLineaOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);

    // Identifica la orden con id y la línea que se edita con lineaId.
    Task<OrdenConsulta> EditarLineaAsync(
        int id,
        int lineaId,
        GuardarLineaOrdenSolicitud solicitud,
        int autorId,
        CancellationToken ct = default);
}