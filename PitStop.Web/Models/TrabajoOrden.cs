using System.ComponentModel.DataAnnotations;

namespace PitStop.Web.Models;

// Contiene los datos de identificación y el estado necesarios para recibir un vehículo.
public sealed record ClienteIngreso(int Id, string Nombre, string Identificacion, bool Activo);

// Valida el cliente, el vehículo, el kilometraje y el motivo al abrir la orden.
public sealed class IngresoOrdenForm
{
    [Range(1, int.MaxValue)]
    public int? ClienteId { get; set; }

    [Required(ErrorMessage = "Selecciona un vehículo.")]
    [Range(1, int.MaxValue)]
    public int? VehiculoId { get; set; }

    [Display(Name = "el kilometraje de ingreso")]
    [Required(ErrorMessage = "Indica el kilometraje de ingreso.")]
    [Range(0, int.MaxValue, ErrorMessage = "El kilometraje debe ser mayor o igual a cero.")]
    public int? KmIngreso { get; set; }

    [Required(ErrorMessage = "Indica el motivo del ingreso.")]
    [StringLength(500, ErrorMessage = "El motivo admite hasta 500 caracteres.")]
    public string? Motivo { get; set; }

    [Display(Name = "el mecánico")]
    [Range(1, int.MaxValue, ErrorMessage = "Selecciona un mecánico válido.")]
    public int? MecanicoId { get; set; }
}

// Mantiene la selección y las opciones disponibles en cada paso del ingreso.
public sealed class VistaIngresoOrden
{
    public string? Buscar { get; init; }
    public Pagina<ClienteIngreso>? Clientes { get; init; }
    public ClienteIngreso? Cliente { get; init; }
    public Pagina<Vehiculo>? Vehiculos { get; init; }
    public Vehiculo? Vehiculo { get; init; }
    public IngresoOrdenForm Formulario { get; init; } = new();
    public IReadOnlyList<Mecanico> Mecanicos { get; init; } = [];
    public bool VehiculoDisponible { get; init; }
}

// Recoge las observaciones y comprueba que los códigos seleccionados sean distintos.
public sealed class DiagnosticoOrdenForm : IValidatableObject
{
    public string? Observaciones { get; set; }
    public List<int> CodigosObdIds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CodigosObdIds.Any(id => id <= 0) || CodigosObdIds.Distinct().Count() != CodigosObdIds.Count)
            yield return new ValidationResult("Selecciona códigos válidos sin duplicados.", [nameof(CodigosObdIds)]);
    }
}

// Distingue los códigos ya asociados de los que todavía se pueden agregar.
public sealed record VistaDiagnostico(Orden Orden, DiagnosticoOrdenForm Formulario, IReadOnlyList<Codigo> Disponibles);
