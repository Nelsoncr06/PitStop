using System;
using System.Threading;
using System.Threading.Tasks;

namespace PitStop.LogicaNegocio.Seguridad
{
    /// <summary>
    /// Control de sesiones para RF-01 y RN-17.
    /// UsuarioId y sesionId se obtendran de la autenticacion validada,
    /// nunca de un propietario enviado libremente por el cliente.
    /// </summary>
    public interface IServicioSesiones
    {
        // Solo llamar despues de verificar credenciales, bloqueo y rol.
        Task<Guid> CrearAsync(
            int usuarioId, CancellationToken cancellationToken = default);

        // Consultar no renueva la actividad: sirve tambien para el sondeo.
        Task<bool> EsValidaAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default);

        // Solo para actividad real autorizada; no para tareas automaticas.
        // Devuelve false si expiro, fue revocada o el usuario esta inactivo.
        Task<bool> RegistrarActividadAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default);

        // Idempotente: cerrar otra vez no cambia la primera fecha de cierre.
        Task RevocarAsync(
            Guid sesionId, int usuarioId,
            CancellationToken cancellationToken = default);
    }
}

