using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

namespace PitStop.Datos.Repositorios;

public interface IClientesConsultaRepositorio
{
    Task<ClienteConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken cancellationToken = default);
    Task<PaginaClientes> ListarAsync(ConsultaClientesSolicitud consulta, int usuarioId, string rol, CancellationToken cancellationToken = default);
}
