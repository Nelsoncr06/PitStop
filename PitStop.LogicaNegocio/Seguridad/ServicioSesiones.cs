using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;

// Gestiona la creación, la vigencia y la revocación de sesiones de usuario.
// se comunica con el repositorio de sesiones para persistir la información de las sesiones.
namespace PitStop.LogicaNegocio.Seguridad
{
    public class ServicioSesiones : IServicioSesiones
    {
        // RN-17. La sesión vence al cumplir exactamente 60 minutos de inactividad.
        private static readonly TimeSpan TiempoInactividad =
            TimeSpan.FromMinutes(60);

        private readonly ISesionesRepositorio _repositorio;
        private readonly TimeProvider _reloj;

        public ServicioSesiones(
            ISesionesRepositorio repositorio,
            TimeProvider reloj)
        {
            _repositorio = repositorio;
            _reloj = reloj;
        }

        // El servicio de autenticación comprueba las credenciales, el bloqueo y el rol antes de llamar a este método.
        public async Task<Guid> CrearAsync(
            int usuarioId,
            CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(usuarioId);

            if (!await _repositorio.ExisteUsuarioActivoAsync(
                usuarioId,
                cancellationToken))
            {
                throw new InvalidOperationException(
                    "No se puede crear la sesion para este usuario.");
            }

            Guid sesionId = Guid.NewGuid();
            DateTime ahoraUtc = _reloj.GetUtcNow().UtcDateTime;

            await _repositorio.CrearAsync(
                sesionId,
                usuarioId,
                ahoraUtc,
                cancellationToken);

            return sesionId;
        }

        // Consulta la vigencia de la sesión con el límite de inactividad calculado en UTC.
        public Task<bool> EsValidaAsync(
            Guid sesionId,
            int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.FromResult(false);
            }

            DateTime limiteUtc =
                _reloj.GetUtcNow().UtcDateTime - TiempoInactividad;

            return _repositorio.EsValidaAsync(
                sesionId,
                usuarioId,
                limiteUtc,
                cancellationToken);
        }

        // RN-19. Devuelve false si la sesión es inválida o inexistente.
        public Task<bool> RegistrarActividadAsync(
            Guid sesionId,
            int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.FromResult(false);
            }

            // Usa la misma hora UTC para registrar la actividad y calcular el límite de inactividad.
            DateTime ahoraUtc = _reloj.GetUtcNow().UtcDateTime;

            return _repositorio.RegistrarActividadAsync(
                sesionId,
                usuarioId,
                ahoraUtc,
                ahoraUtc - TiempoInactividad,
                cancellationToken);
        }

        // RN-18. La revocación finaliza normalmente si la sesión es inválida o inexistente.
        public Task RevocarAsync(
            Guid sesionId,
            int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.CompletedTask;
            }

            return _repositorio.RevocarAsync(
                sesionId,
                usuarioId,
                _reloj.GetUtcNow().UtcDateTime,
                cancellationToken);
        }
    }
}