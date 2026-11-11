using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;

namespace PitStop.LogicaNegocio.Usuarios
{
    public interface IServicioUsuariosConsulta
    {
        Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(CancellationToken cancellationToken = default);
        Task<UsuarioConsulta?> ObtenerAsync(int id, CancellationToken cancellationToken = default);
    }
}
