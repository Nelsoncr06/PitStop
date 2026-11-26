using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

// Define las operaciones de edición e inactivación de cuentas de usuario.
namespace PitStop.Datos.Repositorios;

public interface IAdministracionUsuariosRepositorio
{
    // Identifica al autor del cambio y devuelve los datos actualizados de la cuenta editada.
    Task<UsuarioConsulta> EditarAsync(
        int autorId,
        int usuarioId,
        EditarUsuarioSolicitud solicitud,
        CancellationToken ct);

    // Inactiva la cuenta indicada y revoca sus sesiones.
    Task InactivarAsync(int autorId, int usuarioId, CancellationToken ct);
}