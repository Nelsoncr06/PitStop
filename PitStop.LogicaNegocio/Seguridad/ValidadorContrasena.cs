using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using PitStop.Entidades.Modelos;

// esta clase complementa la política de Identity con la letra exigida por RF-02. La longitud mínima
// y el número se configuran en Program.cs.
namespace PitStop.LogicaNegocio.Seguridad
{
    /// <summary>
    /// Complementa la política de Identity con la letra exigida por RF-02.
    /// La longitud mínima y el número se configuran en Program.cs.
    /// </summary>
    public sealed class ValidadorContrasena : IPasswordValidator<Usuario>
    {
        public Task<IdentityResult> ValidateAsync(
            UserManager<Usuario> manager,
            Usuario user,
            string? password)
        {
            // Puede ser una letra mayúscula o minúscula, incluidas letras con tilde.
            bool contieneLetra = !string.IsNullOrEmpty(password)
                && password.Any(char.IsLetter);

            if (!contieneLetra)
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError
                {
                    Code = "PasswordRequiresLetter",
                    Description = "La contraseña debe contener al menos una letra."
                }));
            }

            return Task.FromResult(IdentityResult.Success);
        }
    }
}
