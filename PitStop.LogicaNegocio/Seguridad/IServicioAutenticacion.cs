using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

namespace PitStop.LogicaNegocio.Seguridad
{
    public interface IServicioAutenticacion
    {
        // null significa credenciales no admitidas, sin revelar el motivo.
        Task<TokenAcceso?> IniciarSesionAsync(LoginSolicitud solicitud,
            CancellationToken cancellationToken = default);
    }
}
