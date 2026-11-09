namespace PitStop.Entidades.Modelos
{
    public class OrdenDetalle
    {
        public int Id { get; set; }

        public int OrdenId { get; set; }

        public string Tipo { get; set; } = string.Empty;

        public int? TipoServicioId { get; set; }

        public string Descripcion { get; set; } = string.Empty;

        public decimal Cantidad { get; set; }

        public decimal PrecioUnitario { get; set; }
    }
}