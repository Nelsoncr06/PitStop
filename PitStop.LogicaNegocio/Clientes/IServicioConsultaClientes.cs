using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.LogicaNegocio.Clientes;

public interface IServicioConsultaClientes
{
    Task<ClienteConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken cancellationToken = default);
    Task<PaginaClientes> ListarAsync(ConsultaClientesSolicitud consulta, int usuarioId, string rol, CancellationToken cancellationToken = default);
}
