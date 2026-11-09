using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;

namespace PitStop.LogicaNegocio.Seguridad
{
    public class ServicioSesiones : IServicioSesiones
    {
        // RN-17. A los 60 minutos exactos la sesion ya no es valida.
        private static readonly TimeSpan TiempoInactividad =
            TimeSpan.FromMinutes(60);

        private readonly ISesionesRepositorio _repositorio;
        private readonly TimeProvider _reloj;

        public ServicioSesiones(
            ISesionesRepositorio repositorio, TimeProvider reloj)
        {
            _repositorio = repositorio;
            _reloj = reloj;
        }

        public async Task<Guid> CrearAsync(
            int usuarioId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(usuarioId);

            if (!await _repositorio.ExisteUsuarioActivoAsync(
                usuarioId, cancellationToken))
            {
                throw new InvalidOperationException(
                    "No se puede crear la sesion para este usuario.");
            }

            // Esto NO verifica una contraseña. El futuro servicio de login
            // debe comprobar credenciales, bloqueo y rol antes de llamarlo.
            Guid sesionId = Guid.NewGuid();
            DateTime ahoraUtc = _reloj.GetUtcNow().UtcDateTime;

            await _repositorio.CrearAsync(
                sesionId, usuarioId, ahoraUtc, cancellationToken);

            return sesionId;
        }

        public Task<bool> EsValidaAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.FromResult(false);
            }

            DateTime limiteUtc =
                _reloj.GetUtcNow().UtcDateTime - TiempoInactividad;

            return _repositorio.EsValidaAsync(
                sesionId, usuarioId, limiteUtc, cancellationToken);
        }

        public Task<bool> RegistrarActividadAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.FromResult(false);
            }

            DateTime ahoraUtc = _reloj.GetUtcNow().UtcDateTime;

            return _repositorio.RegistrarActividadAsync(
                sesionId, usuarioId, ahoraUtc,
                ahoraUtc - TiempoInactividad, cancellationToken);
        }

        public Task RevocarAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (sesionId == Guid.Empty || usuarioId <= 0)
            {
                return Task.CompletedTask;
            }

            return _repositorio.RevocarAsync(
                sesionId, usuarioId,
                _reloj.GetUtcNow().UtcDateTime, cancellationToken);
        }
    }
}

