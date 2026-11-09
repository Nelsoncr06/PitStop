namespace PitStop.Entidades.Modelos
{
    public class AlertaMantenimiento
    {
        public int Id { get; set; }

        public int VehiculoId { get; set; }

        public int TipoServicioId { get; set; }

        public string Estado { get; set; } = string.Empty;

        public int? KmVencimiento { get; set; }

        public DateTime? FechaVencimiento { get; set; }

        public DateTime FechaCalculo { get; set; }
    }
}