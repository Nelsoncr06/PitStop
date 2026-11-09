namespace PitStop.Entidades.Modelos
{
    public class Vehiculo
    {
        public int Id { get; set; }

        public string Placa { get; set; } = string.Empty;

        public string Marca { get; set; } = string.Empty;

        public string Modelo { get; set; } = string.Empty;

        public int Anio { get; set; }

        public string Color { get; set; } = string.Empty;

        public string Combustible { get; set; } = string.Empty;

        public string? Vin { get; set; }

        public int KilometrajeActual { get; set; }

        public int ClienteId { get; set; }

        public bool Activo { get; set; }
    }
}