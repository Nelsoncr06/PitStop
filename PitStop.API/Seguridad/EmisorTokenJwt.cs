using System;
using System.Collections.Generic;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;

// Emite tokens JWT firmados para usuarios activos con una sesión válida.
namespace PitStop.API.Seguridad
{
    public sealed class EmisorTokenJwt : IEmisorToken
    {
        // Compara los nombres de los roles de forma exacta, incluidas las mayúsculas y las tildes.
        private static readonly HashSet<string> RolesPermitidos =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Administrador", "Recepcionista", "Mecánico", "Cliente"
            };

        private readonly UserManager<Usuario> _usuarios;
        private readonly IServicioSesiones _sesiones;
        private readonly OpcionesJwt _opciones;
        private readonly TimeProvider _reloj;
        private readonly SigningCredentials _firma;

        public EmisorTokenJwt(
            UserManager<Usuario> usuarios,
            IServicioSesiones sesiones,
            IOptions<OpcionesJwt> opciones,
            TimeProvider reloj)
        {
            _usuarios = usuarios;
            _sesiones = sesiones;
            _opciones = opciones.Value;
            _reloj = reloj;

            // Valida la configuración antes de preparar la firma de los tokens.
            if (string.IsNullOrWhiteSpace(_opciones.Emisor)
                || string.IsNullOrWhiteSpace(_opciones.Destinatario)
                || _opciones.MinutosValidez <= 0
                || !_opciones.TieneClaveValida())
            {
                throw new InvalidOperationException(
                    "La configuracion JWT no es valida.");
            }

            // Decodifica la clave configurada y prepara la firma HMAC con SHA-256.
            _firma = new SigningCredentials(
                new SymmetricSecurityKey(
                    Convert.FromBase64String(_opciones.ClaveBase64)),
                SecurityAlgorithms.HmacSha256);
        }

        public async Task<TokenAcceso> EmitirAsync(
            int usuarioId,
            Guid sesionId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Comprueba los identificadores y valida la sesión para el usuario indicado.
            if (usuarioId <= 0 || sesionId == Guid.Empty
                || !await _sesiones.EsValidaAsync(
                    sesionId, usuarioId, cancellationToken))
            {
                throw new InvalidOperationException(
                    "No se puede emitir un token para esta sesion.");
            }

            var usuario = await _usuarios.FindByIdAsync(
                usuarioId.ToString(CultureInfo.InvariantCulture));

            // Solo se emiten tokens para cuentas existentes y activas.
            if (usuario is null || !usuario.Activo)
            {
                throw new InvalidOperationException(
                    "No se puede emitir un token para este usuario.");
            }

            // La cuenta debe tener un solo rol y ese rol debe estar permitido en PitStop.
            var roles = await _usuarios.GetRolesAsync(usuario);
            if (roles.Count != 1 || !RolesPermitidos.Contains(roles[0]))
            {
                throw new InvalidOperationException(
                    "El usuario debe tener exactamente un rol valido de PitStop.");
            }

            // Vuelve a comprobar la cancelación después de las consultas y antes de emitir el token.
            cancellationToken.ThrowIfCancellationRequested();

            // JWT expresa las fechas en segundos. La respuesta usa el mismo instante.
            var ahora = DateTimeOffset.FromUnixTimeSeconds(
                _reloj.GetUtcNow().ToUnixTimeSeconds());
            DateTime venceUtc =
                ahora.AddMinutes(_opciones.MinutosValidez).UtcDateTime;

            var claims = new[]
            {
                // Sub identifica al usuario y sid vincula el token con su sesión.
                new Claim(JwtRegisteredClaimNames.Sub,
                    usuario.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim("name", usuario.Nombre),
                new Claim("role", roles[0]),
                new Claim("sid", sesionId.ToString("D")),
                // Cada token tiene su propio identificador y registra cuándo fue emitido.
                new Claim(JwtRegisteredClaimNames.Jti,
                    Guid.NewGuid().ToString("N")),
                new Claim(JwtRegisteredClaimNames.Iat,
                    ahora.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                    ClaimValueTypes.Integer64)
            };

            // Define el emisor, el destinatario y el período durante en que el token es válido.
            var token = new JwtSecurityToken(
                issuer: _opciones.Emisor,
                audience: _opciones.Destinatario,
                claims: claims,
                notBefore: ahora.UtcDateTime,
                expires: venceUtc,
                signingCredentials: _firma);

            // Devuelve el JWT serializado junto con su vencimiento en UTC.
            return new TokenAcceso
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                FechaExpiracionUtc = venceUtc
            };
        }
    }
}