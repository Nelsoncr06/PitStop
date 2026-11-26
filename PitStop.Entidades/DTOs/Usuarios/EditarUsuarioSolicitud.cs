using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json.Serialization;

// Define los datos y las validaciones para editar una cuenta de usuario.
namespace PitStop.Entidades.DTOs.Usuarios;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EditarUsuarioSolicitud : IValidatableObject
{
    [Required]
    public string Nombre { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Correo { get; init; } = string.Empty;

    [Required, RegularExpression("^(Administrador|Recepcionista|Mecánico|Cliente)$")]
    public string Rol { get; init; } = string.Empty;

    // Omitida o null conserva la contraseña. Una cadena vacía es inválida.
    [MinLength(8)]
    public string? Contrasena { get; init; }

    // Si se proporciona una contraseña, exige al menos una letra y un dígito.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Contrasena is not null &&
            (!Contrasena.Any(char.IsLetter) || !Contrasena.Any(char.IsDigit)))
            yield return new ValidationResult(
                "La contraseña debe contener letras y números.",
                new[] { nameof(Contrasena) });
    }
}