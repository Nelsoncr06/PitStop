using System.ComponentModel.DataAnnotations;

namespace PitStop.Entidades.DTOs.Autenticacion
{
    /// <summary>
    /// Datos de entrada para iniciar sesión (RF-01).
    /// No representa una tabla ni modifica el modelo de Entity Framework.
    /// </summary>
    public class LoginSolicitud
    {
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        public string Correo { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        public string Contrasena { get; set; } = string.Empty;
    }
}

