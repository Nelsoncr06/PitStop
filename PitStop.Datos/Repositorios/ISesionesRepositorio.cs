using System;
using System.Threading;
using System.Threading.Tasks;

namespace PitStop.Datos.Repositorios
{
    public interface ISesionesRepositorio
    {
        Task<bool> ExisteUsuarioActivoAsync(
            int usuarioId, CancellationToken cancellationToken = default);

        Task CrearAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            CancellationToken cancellationToken = default);

        Task<bool> EsValidaAsync(
            Guid sesionId, int usuarioId, DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default);

        Task<bool> RegistrarActividadAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default);

        Task RevocarAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            CancellationToken cancellationToken = default);
    }
}

