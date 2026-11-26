using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

// Define la operación de creación de usuarios.
namespace PitStop.Datos.Repositorios
{
    public interface IUsuariosCreacionRepositorio
    {
        // Crea el usuario con los datos de la solicitud y usa administradorId para identificar a quien lo crea.
        Task<ResultadoCreacionUsuario> CrearAsync(
            CrearUsuarioSolicitud solicitud,
            int administradorId,
            CancellationToken cancellationToken = default);
    }
}