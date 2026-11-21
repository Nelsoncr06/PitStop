// Representa una línea de servicio o repuesto en una orden de trabajo.
namespace PitStop.Entidades.Modelos
{
    public class OrdenDetalle
    {
        public int Id { get; set; }

        public int OrdenId { get; set; }

        public string Tipo { get; set; } = string.Empty;

        // Vincula una línea de servicio con su tipo en el catálogo.
        public int? TipoServicioId { get; set; }

        public string Descripcion { get; set; } = string.Empty;

        public decimal Cantidad { get; set; }

        public decimal PrecioUnitario { get; set; }
    }
}