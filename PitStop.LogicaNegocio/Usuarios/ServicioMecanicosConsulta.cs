using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Usuarios;

// Lista los mecánicos activos disponibles para selección.
namespace PitStop.LogicaNegocio.Usuarios;

public sealed class ServicioMecanicosConsulta(IUsuariosConsultaRepositorio usuarios)
{
    public async Task<MecanicoSeleccion[]> ListarAsync(CancellationToken ct)
    {
        var cuentas = await usuarios.ListarAsync(ct);

        // Ordena por nombre y usa el identificador para desempatar.
        return cuentas
            .Where(u => u.Activo && u.Rol == "Mecánico")
            .OrderBy(u => u.Nombre)
            .ThenBy(u => u.Id)
            .Select(u => new MecanicoSeleccion(u.Id, u.Nombre))
            .ToArray();
    }
}