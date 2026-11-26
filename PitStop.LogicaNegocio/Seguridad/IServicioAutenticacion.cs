using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

// esta clase es la interfaz de un servicio de autenticación,
// que se encarga de validar las credenciales de un usuario y generar
// un token de acceso si son válidas. El método IniciarSesionAsync recibe una
// solicitud de inicio de sesión y devuelve un token de acceso o null si las credenciales no son admitidas.
namespace PitStop.LogicaNegocio.Seguridad
{
    public interface IServicioAutenticacion
    {
        // null significa credenciales no admitidas, sin revelar el motivo.
        Task<TokenAcceso?> IniciarSesionAsync(LoginSolicitud solicitud,
            CancellationToken cancellationToken = default);
    }
}
