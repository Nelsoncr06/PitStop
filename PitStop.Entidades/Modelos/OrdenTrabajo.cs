namespace PitStop.Entidades.Modelos
{
    public class OrdenTrabajo
    {
        public int Id { get; set; }

        public string Numero { get; set; } = string.Empty;

        public int VehiculoId { get; set; }

        public int ClienteId { get; set; }

        public int? MecanicoId { get; set; }

        public int CreadaPorId { get; set; }

        public string Estado { get; set; } = string.Empty;

        public int KmIngreso { get; set; }

        public string Motivo { get; set; } = string.Empty;

        public string? ObservacionesDiagnostico { get; set; }

        public string? MotivoCancelacion { get; set; }

        public DateTime FechaCreacion { get; set; }

        public DateTime? FechaEntrega { get; set; }
    }
}