using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.LogicaNegocio.Seguridad;

// Coordina el acceso a la cuenta durante el inicio de sesión.
// se comunica con el repositorio de acceso a la cuenta para evitar conflictos de acceso concurrente.
namespace PitStop.LogicaNegocio.Administracion;

public sealed class ServicioLoginCoordinado(
    AccesoCuentaRepositorio acceso,
    ServicioAutenticacion login)
    : IServicioAutenticacion
{
    // Inicia sesión de manera coordinada para evitar conflictos de acceso a la cuenta.
    public Task<TokenAcceso?> IniciarSesionAsync(
        LoginSolicitud solicitud,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(solicitud.Correo) ||
            string.IsNullOrWhiteSpace(solicitud.Contrasena))
            return Task.FromResult<TokenAcceso?>(null);

        // Usa el correo sin espacios en los extremos para coordinar el acceso.
        return acceso.DuranteLoginAsync(
            solicitud.Correo.Trim(),
            () => login.IniciarSesionAsync(solicitud, cancellationToken),
            cancellationToken);
    }
}