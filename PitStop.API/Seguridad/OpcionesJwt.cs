using System;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;

namespace PitStop.API.Seguridad
{
    /// <summary>
    /// Configuracion local de JWT para RF-01.
    /// No es una entidad ni se incorpora al modelo de base de datos.
    /// La clave se obtiene de User Secrets en desarrollo.
    /// </summary>
    public sealed class OpcionesJwt
    {
        public const string Seccion = "Jwt";

        [Required(ErrorMessage = "Falta Jwt:Emisor.")]
        public string Emisor { get; set; } = string.Empty;

        [Required(ErrorMessage = "Falta Jwt:Destinatario.")]
        public string Destinatario { get; set; } = string.Empty;

        [Required(ErrorMessage = "Falta Jwt:ClaveBase64.")]
        public string ClaveBase64 { get; set; } = string.Empty;

        // Decision tecnica inicial: JWT de 60 minutos con renovacion posterior.
        // La inactividad se comprueba por separado mediante SesionesUsuario.
        [Range(1, int.MaxValue,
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
                bytes = Convert.FromBase64String(ClaveBase64);
                // Minimo 256 bits para la futura firma HMAC-SHA256.
                return bytes.Length >= 32;
            }
            catch (FormatException)
            {
                return false;
            }
            finally
            {
                if (bytes is not null)
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
        }
    }
}

