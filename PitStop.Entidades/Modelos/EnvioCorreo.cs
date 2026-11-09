namespace PitStop.Entidades.Modelos
{
    public class EnvioCorreo
    {
        public int Id { get; set; }

        public int FacturaId { get; set; }

        public string Destino { get; set; } = string.Empty;

        public string Estado { get; set; } = string.Empty;

        public int Intentos { get; set; }

        public string? DetalleError { get; set; }

        public DateTime? FechaUltimoIntento { get; set; }

        public DateTime CreadoEn { get; set; }
    }
}