namespace PitStop.Entidades.DTOs.Usuarios
{
    public sealed class UsuarioConsulta
    {
        public int Id { get; init; }
        public string Nombre { get; init; } = string.Empty;
        public string Correo { get; init; } = string.Empty;
        public string Rol { get; init; } = string.Empty;
        public bool Activo { get; init; }
    }
}
