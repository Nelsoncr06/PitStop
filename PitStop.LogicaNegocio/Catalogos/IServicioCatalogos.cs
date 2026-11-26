using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Catalogos;

// Define el contrato que ServicioCatalogos implementa para gestionar los catálogos de PitStop.
namespace PitStop.LogicaNegocio.Catalogos;

public interface IServicioCatalogos
{
    // Gestiona el catálogo de códigos OBD.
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

    Task<CodigoObdConsulta?> ObtenerCodigoAsync(int id, CancellationToken ct = default);

    Task<PaginaCatalogo<CodigoObdConsulta>> ListarCodigosAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default);

    Task<ResultadoInicializacionObd> InicializarObdAsync(int autorId, CancellationToken ct = default);

    // Gestiona el catálogo de tipos de servicio.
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

    Task<TipoServicioConsulta?> ObtenerTipoAsync(int id, CancellationToken ct = default);

    Task<PaginaCatalogo<TipoServicioConsulta>> ListarTiposAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default);
}