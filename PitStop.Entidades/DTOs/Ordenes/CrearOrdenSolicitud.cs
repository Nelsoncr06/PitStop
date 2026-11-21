using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

// Define los datos y las validaciones para crear una orden de trabajo.
// se comunica con el controlador de ordenes y se utiliza para recibir la solicitud de creación de una orden de trabajo.
namespace PitStop.Entidades.DTOs.Ordenes
{
    // Rechaza las propiedades JSON que la solicitud no reconoce.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class CrearOrdenSolicitud
    {
        [Required(ErrorMessage = "El cliente es obligatorio.")]
        [Range(1, int.MaxValue, ErrorMessage = "El cliente debe tener un identificador positivo.")]
        public int? ClienteId { get; set; }

        [Required(ErrorMessage = "El vehículo es obligatorio.")]
        [Range(1, int.MaxValue, ErrorMessage = "El vehículo debe tener un identificador positivo.")]
        public int? VehiculoId { get; set; }

        [Required(ErrorMessage = "El kilometraje de ingreso es obligatorio.")]
        [Range(0, int.MaxValue, ErrorMessage = "El kilometraje de ingreso debe ser mayor o igual a cero.")]
        public int? KmIngreso { get; set; }

        [Required(ErrorMessage = "El motivo es obligatorio.")]
        [StringLength(500, ErrorMessage = "El motivo admite hasta 500 caracteres.")]
        public string Motivo { get; set; } = string.Empty;

        // Permite asignar un mecánico al crear la orden.
        [Range(1, int.MaxValue, ErrorMessage = "El mecánico debe tener un identificador positivo.")]
        public int? MecanicoId { get; set; }
    }
}