using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Clientes;

// Define las consultas de clientes según la identidad y el rol del usuario solicitante.
namespace PitStop.Datos.Repositorios;

public interface IClientesConsultaRepositorio
{
    // Devuelve la ficha por ID o null si queda fuera de los resultados visibles para el usuario.
    Task<ClienteConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken cancellationToken = default);

    // Aplica los filtros de la solicitud y devuelve una página de los clientes visibles.
    Task<PaginaClientes> ListarAsync(
        ConsultaClientesSolicitud consulta,
        int usuarioId,
        string rol,
        CancellationToken cancellationToken = default);
}