using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

// Define las operaciones de consulta de cuentas de usuario.
namespace PitStop.LogicaNegocio.Usuarios
{
    public interface IServicioUsuariosConsulta
    {
        Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(
            CancellationToken cancellationToken = default);

        // Busca la cuenta por su identificador y devuelve null si no existe.
        Task<UsuarioConsulta?> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default);
    }
}