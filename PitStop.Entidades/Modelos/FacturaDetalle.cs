namespace PitStop.Entidades.Modelos
{
    public class FacturaDetalle
    {
        public int Id { get; set; }

        public int FacturaId { get; set; }

        public string Descripcion { get; set; } = string.Empty;

        public decimal Cantidad { get; set; }

        public decimal PrecioUnitario { get; set; }

        public decimal TotalLinea { get; set; }
    }
}