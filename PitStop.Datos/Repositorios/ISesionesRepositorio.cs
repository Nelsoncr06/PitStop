using System;
using System.Threading;
using System.Threading.Tasks;

// Define las operaciones de consulta y gestión de sesiones de usuario.
namespace PitStop.Datos.Repositorios
{
    public interface ISesionesRepositorio
    {
        // Comprueba si el usuario indicado existe y está activo.
        Task<bool> ExisteUsuarioActivoAsync(
            int usuarioId,
            CancellationToken cancellationToken = default);

        // Crea una sesión para el usuario con la fecha y hora indicadas en UTC.
        Task CrearAsync(
            Guid sesionId,
            int usuarioId,
            DateTime ahoraUtc,
            CancellationToken cancellationToken = default);

        // Comprueba si la sesión del usuario es válida según el límite de inactividad.
        Task<bool> EsValidaAsync(
            Guid sesionId,
            int usuarioId,
            DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default);

        // Registra la actividad de la sesión según el límite de inactividad.
        Task<bool> RegistrarActividadAsync(
            Guid sesionId,
            int usuarioId,
            DateTime ahoraUtc,
            DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default);

        // Revoca la sesión del usuario con la fecha y hora indicadas en UTC.
        Task RevocarAsync(
            Guid sesionId,
            int usuarioId,
            DateTime ahoraUtc,
            CancellationToken cancellationToken = default);
    }
}