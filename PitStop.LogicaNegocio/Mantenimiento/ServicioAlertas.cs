using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Mantenimiento;

// Coordina el cálculo y la consulta de alertas de mantenimiento.
namespace PitStop.LogicaNegocio.Mantenimiento;

public sealed class ServicioAlertas(AlertasRepositorio repositorio)
{
    public Task CalcularDiarioAsync(CancellationToken ct) =>
        repositorio.CalcularDiarioAsync(ct);

    public Task<AlertaConsulta[]> ConsultarAsync(
        int usuarioId,
        string rol,
        int? vehiculoId,
        int? clienteId,
        string? estado,
        CancellationToken ct)
    {
        // Exige un identificador de usuario positivo y un rol admitido.
        if (usuarioId <= 0 || rol is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
            throw new UnauthorizedAccessException();

        // Pasa al repositorio los datos del usuario y los filtros opcionales.
        return repositorio.ConsultarAsync(usuarioId, rol, vehiculoId, clienteId, estado, ct);
    }
}