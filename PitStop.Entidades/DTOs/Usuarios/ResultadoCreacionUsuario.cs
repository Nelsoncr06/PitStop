namespace PitStop.Entidades.DTOs.Usuarios
{
    // Resultado interno de la operacion; el controlador no lo serializa completo.
    public enum EstadoCreacionUsuario
    {
        Creado,
        DatosInvalidos,
        CorreoDuplicado,
        NoAutorizado
    }

    // Incluye la cuenta creada o los errores de validación, según el resultado.
    public sealed class ResultadoCreacionUsuario
    {
        public EstadoCreacionUsuario Estado { get; private init; }
        public UsuarioConsulta? Usuario { get; private init; }
        public string[] Errores { get; private init; } = System.Array.Empty<string>();

        private ResultadoCreacionUsuario() { }

        public static ResultadoCreacionUsuario Creado(UsuarioConsulta usuario) => new()
        {
            Estado = EstadoCreacionUsuario.Creado,
            Usuario = usuario
        };

        public static ResultadoCreacionUsuario Invalido(params string[] errores) => new()
        {
            Estado = EstadoCreacionUsuario.DatosInvalidos,
            Errores = errores
        };

        public static ResultadoCreacionUsuario Duplicado() => new()
        {
            Estado = EstadoCreacionUsuario.CorreoDuplicado
        };

        public static ResultadoCreacionUsuario NoAutorizado() => new()
        {
            Estado = EstadoCreacionUsuario.NoAutorizado
        };
    }
}