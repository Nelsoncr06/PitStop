namespace PitStop.Entidades.Modelos
{
    public class IntentoEnvioCorreo
    {
        public int Id { get; set; }

        public int EnvioCorreoId { get; set; }

        public string Destino { get; set; } = string.Empty;

        public DateTime FechaIntento { get; set; }

        public bool Exitoso { get; set; }

        public string? DetalleError { get; set; }
    }
}