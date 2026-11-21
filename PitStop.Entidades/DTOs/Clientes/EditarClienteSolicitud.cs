using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

// se agrega la anotación JsonUnmappedMemberHandling para que el sistema de serialización de JSON no ignore
// las propiedades no mapeadas y genere un error si se encuentran. Esto ayuda a garantizar que todas las propiedades
// esperadas estén presentes en el objeto JSON durante la deserialización.
// La clase EditarClienteSolicitud representa la solicitud para editar un cliente en la API.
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
