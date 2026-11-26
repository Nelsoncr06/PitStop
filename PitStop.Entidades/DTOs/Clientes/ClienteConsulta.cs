namespace PitStop.Entidades.DTOs.Clientes
{
    // se crea un DTO para la consulta de clientes, este DTO se utiliza para mapear
    // los datos de la entidad Cliente a un objeto que se pueda enviar al cliente o a la capa de presentación.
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
