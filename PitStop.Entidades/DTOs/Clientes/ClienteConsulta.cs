namespace PitStop.Entidades.DTOs.Clientes
{
    public sealed class ClienteConsulta
    {
        public int Id { get; init; }
        public string Identificacion { get; init; } = string.Empty;
        public string Nombre { get; init; } = string.Empty;
        public string Telefono { get; init; } = string.Empty;
        public string Correo { get; init; } = string.Empty;
        public string? Direccion { get; init; }
        public bool Activo { get; init; }
        public int? UsuarioId { get; init; }
    }
}
