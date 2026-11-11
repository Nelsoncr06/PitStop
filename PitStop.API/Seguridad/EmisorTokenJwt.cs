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

namespace PitStop.API.Seguridad
{
    public sealed class EmisorTokenJwt : IEmisorToken
    {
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

            if (string.IsNullOrWhiteSpace(_opciones.Emisor)
                || string.IsNullOrWhiteSpace(_opciones.Destinatario)
                || _opciones.MinutosValidez <= 0
                || !_opciones.TieneClaveValida())
            {
                throw new InvalidOperationException(
                    "La configuracion JWT no es valida.");
            }

            _firma = new SigningCredentials(
                new SymmetricSecurityKey(
                    Convert.FromBase64String(_opciones.ClaveBase64)),
                SecurityAlgorithms.HmacSha256);
        }

        public async Task<TokenAcceso> EmitirAsync(
            int usuarioId, Guid sesionId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (usuarioId <= 0 || sesionId == Guid.Empty
                || !await _sesiones.EsValidaAsync(
                    sesionId, usuarioId, cancellationToken))
            {
                throw new InvalidOperationException(
                    "No se puede emitir un token para esta sesion.");
            }

            var usuario = await _usuarios.FindByIdAsync(
                usuarioId.ToString(CultureInfo.InvariantCulture));

            if (usuario is null || !usuario.Activo)
            {
                throw new InvalidOperationException(
                    "No se puede emitir un token para este usuario.");
            }

            var roles = await _usuarios.GetRolesAsync(usuario);
            if (roles.Count != 1 || !RolesPermitidos.Contains(roles[0]))
            {
                throw new InvalidOperationException(
                    "El usuario debe tener exactamente un rol valido de PitStop.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // JWT expresa las fechas en segundos. La respuesta usa el mismo instante.
            var ahora = DateTimeOffset.FromUnixTimeSeconds(
                _reloj.GetUtcNow().ToUnixTimeSeconds());
            DateTime venceUtc =
                ahora.AddMinutes(_opciones.MinutosValidez).UtcDateTime;

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub,
                    usuario.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim("name", usuario.Nombre),
                new Claim("role", roles[0]),
                new Claim("sid", sesionId.ToString("D")),
                new Claim(JwtRegisteredClaimNames.Jti,
                    Guid.NewGuid().ToString("N")),
                new Claim(JwtRegisteredClaimNames.Iat,
                    ahora.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                    ClaimValueTypes.Integer64)
            };

            var token = new JwtSecurityToken(
                issuer: _opciones.Emisor,
                audience: _opciones.Destinatario,
                claims: claims,
                notBefore: ahora.UtcDateTime,
                expires: venceUtc,
                signingCredentials: _firma);

            return new TokenAcceso
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                FechaExpiracionUtc = venceUtc
            };
        }
    }
}

