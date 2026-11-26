using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

// Define las operaciones de listado y consulta por ID de los usuarios.
namespace PitStop.Datos.Repositorios
{
    public interface IUsuariosConsultaRepositorio
    {
        // Devuelve una lista de solo lectura con los datos de los usuarios.
        Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(
            CancellationToken cancellationToken = default);

        // Devuelve el usuario por ID o null si no se encuentra.
        Task<UsuarioConsulta?> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default);
    }
}