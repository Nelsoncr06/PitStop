using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

namespace PitStop.LogicaNegocio.Usuarios
{
    public interface IServicioCreacionUsuarios
    {
        Task<ResultadoCreacionUsuario> CrearAsync(CrearUsuarioSolicitud solicitud,
            int administradorId, CancellationToken cancellationToken = default);
    }
}
