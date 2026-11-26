using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.Modelos;

// Gestiona la vigencia y la revocación de las sesiones de usuario.
namespace PitStop.Datos.Repositorios
{
    public class SesionesRepositorio : ISesionesRepositorio
    {
        private readonly PitStopDbContext _contexto;

        public SesionesRepositorio(PitStopDbContext contexto)
        {
            _contexto = contexto;
        }

        // Comprueba si la cuenta del usuario está activa.
        public Task<bool> ExisteUsuarioActivoAsync(
            int usuarioId, CancellationToken cancellationToken = default)
        {
            return _contexto.Users.AsNoTracking()
                .AnyAsync(usuario => usuario.Id == usuarioId && usuario.Activo,
                    cancellationToken);
        }

        // Registra la sesión con su fecha de creación y de última actividad.
        public async Task CrearAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            CancellationToken cancellationToken = default)
        {
            var sesion = new SesionUsuario
            {
                Id = sesionId,
                UsuarioId = usuarioId,
                FechaCreacionUtc = ahoraUtc,
                UltimaActividadUtc = ahoraUtc,
                FechaRevocacionUtc = null
            };

            _contexto.SesionesUsuario.Add(sesion);
            await _contexto.SaveChangesAsync(cancellationToken);
        }

        // Comprueba si la sesión del usuario sigue vigente.
        public Task<bool> EsValidaAsync(
            Guid sesionId, int usuarioId, DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default)
        {
            return SesionesVigentes(sesionId, usuarioId, limiteInactividadUtc)
                .AnyAsync(cancellationToken);
        }

        // Actualiza la última actividad de una sesión vigente.
        public async Task<bool> RegistrarActividadAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default)
        {
            // La comprobacion y la actualizacion ocurren en una sola sentencia.
            // No usar una lectura seguida de SaveChanges para renovar sesiones.
            int actualizadas = await SesionesVigentes(
                    sesionId, usuarioId, limiteInactividadUtc)
                .ExecuteUpdateAsync(actualizacion => actualizacion
                    .SetProperty(sesion => sesion.UltimaActividadUtc,
                        sesion => sesion.UltimaActividadUtc < ahoraUtc
                            ? ahoraUtc
                            : sesion.UltimaActividadUtc),
                    cancellationToken);

            // Concurrencia: una solicitud anterior no hace retroceder la fecha.
            // La actualizacion nunca modifica FechaRevocacionUtc.
            return actualizadas == 1;
        }

        // Registra la primera revocación de la sesión.
        public async Task RevocarAsync(
            Guid sesionId, int usuarioId, DateTime ahoraUtc,
            CancellationToken cancellationToken = default)
        {
            // Se conserva la primera fecha de revocacion. Repetir no cambia nada.
            // Tambien se permite revocar una sesion que ya expiro por inactividad.
            await _contexto.SesionesUsuario
                .Where(sesion => sesion.Id == sesionId
                    && sesion.UsuarioId == usuarioId
                    && sesion.FechaRevocacionUtc == null)
                .ExecuteUpdateAsync(actualizacion => actualizacion
                    .SetProperty(sesion => sesion.FechaRevocacionUtc,
                        (DateTime?)ahoraUtc),
                    cancellationToken);
        }

        // Filtra las sesiones vigentes de cuentas activas según el límite de inactividad.
        private IQueryable<SesionUsuario> SesionesVigentes(
            Guid sesionId, int usuarioId, DateTime limiteInactividadUtc)
        {
            return _contexto.SesionesUsuario.AsNoTracking()
                .Where(sesion => sesion.Id == sesionId
                    && sesion.UsuarioId == usuarioId
                    && sesion.FechaRevocacionUtc == null
                    && sesion.UltimaActividadUtc > limiteInactividadUtc
                    && _contexto.Users.Any(usuario =>
                        usuario.Id == sesion.UsuarioId && usuario.Activo));
        }
    }
}
