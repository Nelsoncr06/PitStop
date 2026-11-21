using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

// Define los datos y las validaciones para registrar una ficha de cliente.
namespace PitStop.Entidades.DTOs.Clientes
{
    // Rechaza las propiedades JSON que la solicitud no reconoce.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class CrearClienteSolicitud
    {
        [Required(ErrorMessage = "La identificación es obligatoria.")]
        [StringLength(30, ErrorMessage = "La identificación admite hasta 30 caracteres.")]
        public string Identificacion { get; set; } = string.Empty;

        [Required(ErrorMessage = "El nombre es obligatorio.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [RegularExpression(@"\A[0-9]{8}\z", ErrorMessage = "El teléfono debe contener exactamente ocho dígitos.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        public string Correo { get; set; } = string.Empty;

        // Se conserva la opcionalidad de la columna existente.
        public string? Direccion { get; set; }

        // Permite vincular la ficha a una cuenta de usuario.
        [Range(1, int.MaxValue, ErrorMessage = "El usuario vinculado debe tener un identificador positivo.")]
        public int? UsuarioId { get; set; }
    }
}