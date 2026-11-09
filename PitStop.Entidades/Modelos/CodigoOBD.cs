namespace PitStop.Entidades.Modelos
{
    public class CodigoOBD
    {
        public int Id { get; set; }

        public string Codigo { get; set; } = string.Empty;

        public string Descripcion { get; set; } = string.Empty;

        public string Sistema { get; set; } = string.Empty;

        public string CausasProbables { get; set; } = string.Empty;

        public string Gravedad { get; set; } = string.Empty;

        public bool Activo { get; set; }
    }
}