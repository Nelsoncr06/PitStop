using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.LogicaNegocio.Seguridad;

namespace PitStop.LogicaNegocio.Administracion;

public sealed class ServicioLoginCoordinado(AccesoCuentaRepositorio acceso, ServicioAutenticacion login)
    : IServicioAutenticacion
{
    public Task<TokenAcceso?> IniciarSesionAsync(LoginSolicitud solicitud, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(solicitud.Correo) || string.IsNullOrWhiteSpace(solicitud.Contrasena))
            return Task.FromResult<TokenAcceso?>(null);
        return acceso.DuranteLoginAsync(solicitud.Correo.Trim(),
            () => login.IniciarSesionAsync(solicitud, cancellationToken), cancellationToken);
    }
}
