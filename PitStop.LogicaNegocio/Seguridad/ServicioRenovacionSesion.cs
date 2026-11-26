using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

// esta clase es un servicio de logica de negocio que se encarga de renovar
// la sesion del usuario, emitiendo un nuevo token de acceso si la sesion es valida y el usuario esta activo.
namespace PitStop.LogicaNegocio.Seguridad
{
    public sealed class ServicioRenovacionSesion : IServicioRenovacionSesion
    {
        private readonly IServicioSesiones _sesiones;
        private readonly IEmisorToken _emisor;

        public ServicioRenovacionSesion(IServicioSesiones sesiones, IEmisorToken emisor)
        {
            _sesiones = sesiones;
            _emisor = emisor;
        }

        public async Task<TokenAcceso?> RenovarAsync(int usuarioId, Guid sesionId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (usuarioId <= 0 || sesionId == Guid.Empty
                || !await _sesiones.EsValidaAsync(sesionId, usuarioId, cancellationToken))
                return null;

            // Emitir vuelve a comprobar sesion, usuario activo y rol actual.
            // Si falla, la actividad no se ha prolongado.
            TokenAcceso token;
            try
            {
                token = await _emisor.EmitirAsync(usuarioId, sesionId, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                // El cierre/vencimiento pudo ocurrir entre las comprobaciones.
                if (!await _sesiones.EsValidaAsync(sesionId, usuarioId, cancellationToken))
                    return null;
                throw;
            }

            // La actualizacion existente comprueba vigencia y revocacion en SQL.
            // Si hubo logout o vencimiento durante la emision, descartar el JWT.
            if (!await _sesiones.RegistrarActividadAsync(sesionId, usuarioId, cancellationToken))
                return null;

            return token;
        }
    }
}
