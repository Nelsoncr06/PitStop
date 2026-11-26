namespace PitStop.Entidades.DTOs.Usuarios
{
    // sirve para mostrar la información del usuario en la consulta de usuarios
    // se comunica con el servicio de usuarios y se utiliza en la capa de presentación
    public sealed class UsuarioConsulta
    {
        public int Id { get; init; }
        public string Nombre { get; init; } = string.Empty;
        public string Correo { get; init; } = string.Empty;
        public string Rol { get; init; } = string.Empty;
        public bool Activo { get; init; }
    }
}
