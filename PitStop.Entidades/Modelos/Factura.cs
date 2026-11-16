namespace PitStop.Entidades.Modelos
{
    public class Factura
    {
        public int Id { get; set; }

        public string Numero { get; set; } = string.Empty;

        public int OrdenId { get; set; }

        public int ClienteId { get; set; }

        public DateTime FechaEmision { get; set; }

        public decimal Subtotal { get; set; }

        public decimal PorcentajeIva { get; set; }

        public decimal MontoIva { get; set; }

        public decimal Total { get; set; }

        public string Estado { get; set; } = string.Empty;

        public string? MotivoAnulacion { get; set; }

        public int EmitidaPorId { get; set; }

        public string? DatosEmisionJson { get; set; }
        public byte[]? PdfOriginal { get; set; }
        public int? FacturaSustituidaId { get; set; }
        public int? PagoReconocidoId { get; set; }
    }
}