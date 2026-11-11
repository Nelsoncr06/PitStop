using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

namespace PitStop.Datos.Repositorios
{
    public interface IUsuariosCreacionRepositorio
    {
        Task<ResultadoCreacionUsuario> CrearAsync(CrearUsuarioSolicitud solicitud,
            int administradorId, CancellationToken cancellationToken = default);
    }
}
