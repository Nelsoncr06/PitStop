using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Administracion;

namespace PitStop.Datos.Repositorios;

public interface IConfiguracionTallerRepositorio
{
    Task<ConfiguracionConsulta> ConsultarAsync(CancellationToken ct);
    Task<ConfiguracionConsulta> CambiarAsync(int autorId, CambiarConfiguracionSolicitud solicitud, CancellationToken ct);
}
