using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.Modelos;

namespace PitStop.Datos.Repositorios
// clase de repositorio para la gestión de sesiones de usuario, implementa ISesionesRepositorio
//realiza operaciones de gestión de sesiones de usuario en la base de datos utilizando Entity Framework Core
{
    public class SesionesRepositorio : ISesionesRepositorio
    {
        private readonly PitStopDbContext _contexto;

        public SesionesRepositorio(PitStopDbContext contexto)
        {
            _contexto = contexto;
        }

        public Task<bool> ExisteUsuarioActivoAsync(
            int usuarioId, CancellationToken cancellationToken = default)
        {
            return _contexto.Users.AsNoTracking()
                .AnyAsync(usuario => usuario.Id == usuarioId && usuario.Activo,
                    cancellationToken);
        }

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

        public Task<bool> EsValidaAsync(
            Guid sesionId, int usuarioId, DateTime limiteInactividadUtc,
            CancellationToken cancellationToken = default)
        {
            return SesionesVigentes(sesionId, usuarioId, limiteInactividadUtc)
                .AnyAsync(cancellationToken);
        }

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

