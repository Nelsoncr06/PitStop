using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Catalogos;

namespace PitStop.LogicaNegocio.Catalogos;
// clase para definir los servicios de catalogos, que se implementan en ServicioCatalogos
// aqui se definen los metodos que se van a implementar en la clase ServicioCatalogos, para que puedan ser utilizados por otras clases, como el controlador de catalogos

public interface IServicioCatalogos
{
    Task<CodigoObdConsulta> CrearCodigoAsync(CodigoObdSolicitud s, int autorId, CancellationToken ct = default);
    Task<CodigoObdConsulta> EditarCodigoAsync(int id, CodigoObdSolicitud s, int autorId, CancellationToken ct = default);
    Task InactivarCodigoAsync(int id, int autorId, CancellationToken ct = default);
    Task<CodigoObdConsulta?> ObtenerCodigoAsync(int id, CancellationToken ct = default);
    Task<PaginaCatalogo<CodigoObdConsulta>> ListarCodigosAsync(ConsultaCatalogoSolicitud s, CancellationToken ct = default);
    Task<ResultadoInicializacionObd> InicializarObdAsync(int autorId, CancellationToken ct = default);
    Task<TipoServicioConsulta> CrearTipoAsync(TipoServicioSolicitud s, int autorId, CancellationToken ct = default);
    Task<TipoServicioConsulta> EditarTipoAsync(int id, TipoServicioSolicitud s, int autorId, CancellationToken ct = default);
    Task InactivarTipoAsync(int id, int autorId, CancellationToken ct = default);
    Task<TipoServicioConsulta?> ObtenerTipoAsync(int id, CancellationToken ct = default);
    Task<PaginaCatalogo<TipoServicioConsulta>> ListarTiposAsync(ConsultaCatalogoSolicitud s, CancellationToken ct = default);
}
