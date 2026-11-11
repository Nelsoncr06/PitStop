using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

namespace PitStop.Datos.Repositorios;

public interface IAdministracionUsuariosRepositorio
{
    Task<UsuarioConsulta> EditarAsync(int autorId, int usuarioId, EditarUsuarioSolicitud solicitud, CancellationToken ct);
    Task InactivarAsync(int autorId, int usuarioId, CancellationToken ct);
}
