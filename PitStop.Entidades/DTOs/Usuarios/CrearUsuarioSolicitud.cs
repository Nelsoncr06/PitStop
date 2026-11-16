using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace PitStop.Entidades.DTOs.Usuarios
// DTO para la creación de un usuario en PitStop.
// Contiene validaciones de datos para el nombre, correo, rol y contraseña.
{
    public sealed class CrearUsuarioSolicitud : IValidatableObject
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        [StringLength(256, ErrorMessage = "El correo admite hasta 256 caracteres.")]
        public string Correo { get; set; } = string.Empty;

        [Required(ErrorMessage = "El rol es obligatorio.")]
        [RegularExpression("^(Administrador|Recepcionista|Mecánico|Cliente)$",
            ErrorMessage = "Selecciona uno de los cuatro roles de PitStop.")]
        public string Rol { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [MinLength(8, ErrorMessage = "La contraseña requiere al menos 8 caracteres.")]
        public string Contrasena { get; set; } = string.Empty;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!string.IsNullOrEmpty(Contrasena)
                && (!Contrasena.Any(char.IsLetter) || !Contrasena.Any(char.IsDigit)))
                yield return new ValidationResult("La contraseña debe contener letras y números.",
                    new[] { nameof(Contrasena) });
        }
    }
}
