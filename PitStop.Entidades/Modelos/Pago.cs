namespace PitStop.Entidades.Modelos
{
    public class Pago
    {
        public int Id { get; set; }

        public int FacturaId { get; set; }

        public string Metodo { get; set; } = string.Empty;

        public decimal Monto { get; set; }

        public string? Referencia { get; set; }

        public DateTime FechaPago { get; set; }

        public int RegistradoPorId { get; set; }
    }
}