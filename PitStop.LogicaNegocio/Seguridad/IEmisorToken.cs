using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Autenticacion;

namespace PitStop.LogicaNegocio.Seguridad
{
    public interface IEmisorToken
    {
        // El login debe autenticar primero. Este metodo no verifica contraseñas.
        // El rol y el nombre se consultan en Identity, no se reciben del navegador.
        Task<TokenAcceso> EmitirAsync(
            int usuarioId, Guid sesionId,
            CancellationToken cancellationToken = default);
    }
}

