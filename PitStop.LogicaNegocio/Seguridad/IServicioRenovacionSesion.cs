using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

// esta clase es la que se encarga de renovar el token de acceso, es decir,
// cuando el token de acceso expira, se puede llamar a este servicio para obtener
// un nuevo token de acceso sin necesidad de volver a autenticarse.
namespace PitStop.LogicaNegocio.Seguridad
{
    public interface IServicioRenovacionSesion
    {
        Task<TokenAcceso?> RenovarAsync(int usuarioId, Guid sesionId,
            CancellationToken cancellationToken = default);
    }
}
