using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

// Define el contrato para crear cuentas de usuario en PitStop.
namespace PitStop.LogicaNegocio.Usuarios
{
    public interface IServicioCreacionUsuarios
    {
        // Usa administradorId para identificar al administrador que solicita el alta.
        Task<ResultadoCreacionUsuario> CrearAsync(
            CrearUsuarioSolicitud solicitud,
            int administradorId,
            CancellationToken cancellationToken = default);
    }
}