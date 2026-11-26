using System.ComponentModel.DataAnnotations;

namespace PitStop.Web.Models;

// Valida los criterios de búsqueda y la página solicitada en el listado de órdenes.
public sealed class FiltroOrdenes : IValidatableObject
{
    [StringLength(20, ErrorMessage = "La placa admite hasta 20 caracteres.")]
    public string? Placa { get; set; }

    public string? Estado { get; set; }

    [Display(Name = "la fecha inicial")]
    public DateOnly? FechaDesde { get; set; }

    [Display(Name = "la fecha final")]
    public DateOnly? FechaHasta { get; set; }

    [Display(Name = "la página")]
    [Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor que cero.")]
    public int Pagina { get; set; } = 1;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(Estado) && !Estados.Todos.Contains(Estado.Trim()))
            yield return new ValidationResult("Selecciona un estado de la lista.", [nameof(Estado)]);

        if (FechaDesde > FechaHasta)
            yield return new ValidationResult("La fecha inicial debe ser menor o igual a la final.");
    }
}

// Conserva los filtros y el enlace de regreso cuando se abre una orden desde el listado.
public sealed record ListaOrdenes(FiltroOrdenes Filtro, Pagina<Orden>? Resultado = null, string? RutaLista = null);

// Entrega a la tabla compartida las filas y el origen de navegación.
public sealed record TablaOrdenes(IReadOnlyList<Orden> Elementos, string? RutaLista = null);
