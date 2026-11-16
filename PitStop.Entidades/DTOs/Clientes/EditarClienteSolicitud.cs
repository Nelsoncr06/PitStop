using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PitStop.Entidades.DTOs.Clientes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EditarClienteSolicitud
{
    [Required, StringLength(30)]
    public string Identificacion { get; set; } = string.Empty;
    [Required]
    public string Nombre { get; set; } = string.Empty;
    [Required, RegularExpression(@"\A[0-9]{8}\z", ErrorMessage = "El teléfono debe contener exactamente ocho dígitos.")]
    public string Telefono { get; set; } = string.Empty;
    [Required, EmailAddress]
    public string Correo { get; set; } = string.Empty;
    public string? Direccion { get; set; }

    // PUT recibe la ficha completa. Null deja al cliente sin cuenta vinculada.
    [Range(1, int.MaxValue)]
    public int? UsuarioId { get; set; }
}
