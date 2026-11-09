namespace PitStop.Entidades.Modelos
{
    public class TipoServicio
    {
        public int Id { get; set; }

        public string Nombre { get; set; } = string.Empty;

        public string Categoria { get; set; } = string.Empty;

        public decimal PrecioBase { get; set; }

        public int? IntervaloKm { get; set; }

        public int? IntervaloMeses { get; set; }

        public bool Activo { get; set; }
    }
}