using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

namespace PitStop.LogicaNegocio.Seguridad
{
    public interface IServicioRenovacionSesion
    {
        Task<TokenAcceso?> RenovarAsync(int usuarioId, Guid sesionId,
            CancellationToken cancellationToken = default);
    }
}
