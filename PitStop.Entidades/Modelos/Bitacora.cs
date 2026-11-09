namespace PitStop.Entidades.Modelos
{
    public class Bitacora
    {
        public int Id { get; set; }

        public int UsuarioId { get; set; }

        public string Accion { get; set; } = string.Empty;

        public string Entidad { get; set; } = string.Empty;

        public int EntidadId { get; set; }

        public string? Detalle { get; set; }

        public DateTime Fecha { get; set; }
    }
}