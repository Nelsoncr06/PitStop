using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Catalogos;

// Define las operaciones de persistencia para los catálogos de códigos OBD y tipos de servicio.
namespace PitStop.Datos.Repositorios;

public interface ICatalogosRepositorio
{
    // Las operaciones de escritura reciben el ID del usuario que realiza el cambio.
    Task<CodigoObdConsulta> CrearCodigoAsync(
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default);

    Task<CodigoObdConsulta> EditarCodigoAsync(
        int id,
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default);

    Task InactivarCodigoAsync(int id, int autorId, CancellationToken ct = default);

    // Las consultas OBD devuelven únicamente códigos activos.
    Task<CodigoObdConsulta?> ObtenerCodigoAsync(int id, CancellationToken ct = default);

    Task<PaginaCatalogo<CodigoObdConsulta>> ListarCodigosAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default);

    // Carga los códigos iniciales que faltan e informa cuántos ya existían.
    Task<ResultadoInicializacionObd> InicializarObdAsync(int autorId, CancellationToken ct = default);

    Task<TipoServicioConsulta> CrearTipoAsync(
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default);

    Task<TipoServicioConsulta> EditarTipoAsync(
        int id,
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default);

    Task InactivarTipoAsync(int id, int autorId, CancellationToken ct = default);

    // Las consultas de tipos de servicio también se limitan a registros activos.
    Task<TipoServicioConsulta?> ObtenerTipoAsync(int id, CancellationToken ct = default);

    Task<PaginaCatalogo<TipoServicioConsulta>> ListarTiposAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default);
}