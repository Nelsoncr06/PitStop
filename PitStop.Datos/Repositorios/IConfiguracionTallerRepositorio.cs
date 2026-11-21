using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Administracion;

// Define las operaciones de consulta y actualización de la configuración del taller.
namespace PitStop.Datos.Repositorios;

public interface IConfiguracionTallerRepositorio
{
    // Devuelve la configuración actual del taller.
    Task<ConfiguracionConsulta> ConsultarAsync(CancellationToken ct);

    // Aplica los cambios solicitados y usa autorId para identificar a quien los realiza.
    Task<ConfiguracionConsulta> CambiarAsync(
        int autorId,
        CambiarConfiguracionSolicitud solicitud,
        CancellationToken ct);
}