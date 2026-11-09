namespace PitStop.Entidades.Modelos
{
    public class Cliente
    {
        public int Id { get; set; }

        public string Identificacion { get; set; } = string.Empty;

        public string Nombre { get; set; } = string.Empty;

        public string Telefono { get; set; } = string.Empty;

        public string Correo { get; set; } = string.Empty;

        public string? Direccion { get; set; }

        public bool Activo { get; set; }

        public int? UsuarioId { get; set; }
    }
}