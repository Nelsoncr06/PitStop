using System;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;

// Define los parámetros de emisión y validación de los tokens JWT de PitStop.
namespace PitStop.API.Seguridad
{
    /// <summary>
    /// Configuracion local de JWT para RF-01.
    /// No es una entidad ni se incorpora al modelo de base de datos.
    /// La clave se obtiene de User Secrets en desarrollo.
    /// </summary>
    public sealed class OpcionesJwt
    {
        // Nombre de la sección desde la que se cargan estas opciones.
        public const string Seccion = "Jwt";

        // Identifica a la aplicación que emite el token.
        [Required(ErrorMessage = "Falta Jwt:Emisor.")]
        public string Emisor { get; set; } = string.Empty;

        // Identifica a la aplicación o servicio para el que se emite el token.
        [Required(ErrorMessage = "Falta Jwt:Destinatario.")]
        public string Destinatario { get; set; } = string.Empty;

        // Contiene la clave de firma codificada en Base64.
        [Required(ErrorMessage = "Falta Jwt:ClaveBase64.")]
        public string ClaveBase64 { get; set; } = string.Empty;

        // Decision tecnica inicial: JWT de 60 minutos con renovacion posterior.
        // La inactividad se comprueba por separado mediante SesionesUsuario.
        [Range(
            1,
            int.MaxValue,
            ErrorMessage = "Jwt:MinutosValidez debe ser mayor que cero.")]
        public int MinutosValidez { get; set; } = 60;

        public bool TieneClaveValida()
        {
            if (string.IsNullOrWhiteSpace(ClaveBase64))
            {
                return false;
            }

            byte[]? bytes = null;
            try
            {
                // La longitud se comprueba sobre los bytes decodificados.
                bytes = Convert.FromBase64String(ClaveBase64);
                // Minimo 256 bits para la futura firma HMAC-SHA256.
                return bytes.Length >= 32;
            }
            catch (FormatException)
            {
                // Rechaza la clave si el texto tiene un formato Base64 inválido.
                return false;
            }
            finally
            {
                if (bytes is not null)
                {
                    // Sobrescribe la copia temporal de la clave antes de salir del método.
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
        }
    }
}