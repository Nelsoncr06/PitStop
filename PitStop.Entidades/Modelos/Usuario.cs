using Microsoft.AspNetCore.Identity;

namespace PitStop.Entidades.Modelos
{
    public class Usuario : IdentityUser<int>
    {
        public string Nombre { get; set; } = string.Empty;

        public bool Activo { get; set; }
    }
}