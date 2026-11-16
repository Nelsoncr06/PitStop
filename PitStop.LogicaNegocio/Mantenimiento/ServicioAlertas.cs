using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Mantenimiento;

namespace PitStop.LogicaNegocio.Mantenimiento;

public sealed class ServicioAlertas(AlertasRepositorio repositorio)
{
    public Task CalcularDiarioAsync(CancellationToken ct) => repositorio.CalcularDiarioAsync(ct);

    public Task<AlertaConsulta[]> ConsultarAsync(int usuarioId, string rol, int? vehiculoId, int? clienteId,
        string? estado, CancellationToken ct)
    {
        if (usuarioId <= 0 || rol is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
            throw new UnauthorizedAccessException();
        return repositorio.ConsultarAsync(usuarioId, rol, vehiculoId, clienteId, estado, ct);
    }
}
