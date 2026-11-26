using System;
using System.Collections.Generic;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PitStop.API.Seguridad;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;
using Xunit;

namespace PitStop.Pruebas.Seguridad
{
    // Pruebas del emisor: identidades y sesiones controladas, firma real.
    // No usa la base de datos ni lee los secretos de la API.
    public class EmisorTokenJwtTests
    {
        [Fact]
        public async Task Emitir_ProduceFirmaValidaYClaimsEsperados()
        {
            using var e = new Escenario();
            var respuesta = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var lector = new JwtSecurityTokenHandler { MapInboundClaims = false };

            ClaimsPrincipal identidad = lector.ValidateToken(
                respuesta.Token, e.Parametros(), out SecurityToken validado);

            var jwt = Assert.IsType<JwtSecurityToken>(validado);
            Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Header.Alg);
            Assert.Equal(e.UsuarioId.ToString(CultureInfo.InvariantCulture),
                identidad.FindFirst("sub")?.Value);
            Assert.Equal("Usuario ficticio", identidad.FindFirst("name")?.Value);
            Assert.Equal("Recepcionista", identidad.FindFirst("role")?.Value);
            Assert.Equal(e.SesionId.ToString("D"), identidad.FindFirst("sid")?.Value);
            Assert.Equal(e.Opciones.Emisor, jwt.Issuer);
            Assert.Equal(e.Opciones.Destinatario, Assert.Single(jwt.Audiences));
            Assert.Equal("Bearer", respuesta.Tipo);
            Assert.Equal(jwt.ValidTo, respuesta.FechaExpiracionUtc);
            Assert.False(string.IsNullOrWhiteSpace(
                identidad.FindFirst(JwtRegisteredClaimNames.Jti)?.Value));
        }

        [Fact]
        public async Task Emitir_DosTokensTienenJtiDistintosParaLaMismaSesion()
        {
            using var e = new Escenario();
            var primero = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var segundo = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var lector = new JwtSecurityTokenHandler();

            var jwt1 = lector.ReadJwtToken(primero.Token);
            var jwt2 = lector.ReadJwtToken(segundo.Token);

            Assert.NotEqual(jwt1.Id, jwt2.Id);
            Assert.Equal(
                jwt1.Claims.Single(c => c.Type == "sid").Value,
                jwt2.Claims.Single(c => c.Type == "sid").Value);
        }

        [Fact]
        public async Task Emitir_NoIncluyeContraseñaHashNiClaveDeFirma()
        {
            using var e = new Escenario();
            var respuesta = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(respuesta.Token);

            Assert.DoesNotContain(jwt.Claims, c =>
                c.Type.Equals("PasswordHash", StringComparison.OrdinalIgnoreCase)
                || c.Type.Equals("Contrasena", StringComparison.OrdinalIgnoreCase)
                || c.Type.Equals("ClaveBase64", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(jwt.Claims,
                c => c.Value == e.Opciones.ClaveBase64);
            Assert.DoesNotContain(jwt.Claims,
                c => c.Value == e.Usuarios.Usuario!.PasswordHash);
        }

        [Fact]
        public async Task Emitir_SesionInvalidaSeRechaza()
        {
            using var e = new Escenario();
            e.Sesiones.Vigente = false;

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Fact]
        public async Task Emitir_UsuarioInactivoSeRechaza()
        {
            using var e = new Escenario();
            e.Usuarios.Usuario!.Activo = false;

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Fact]
        public async Task Emitir_UsuarioInexistenteSeRechaza()
        {
            using var e = new Escenario();
            e.Usuarios.Usuario = null;

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Fact]
        public async Task Emitir_SinRolSeRechaza()
        {
            using var e = new Escenario();
            e.Usuarios.Roles.Clear();

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Fact]
        public async Task Emitir_VariosRolesSeRechazan()
        {
            using var e = new Escenario();
            e.Usuarios.Roles.Add("Administrador");

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Theory]
        [InlineData("Supervisor")]
        [InlineData("mecanico")]
        [InlineData("")]
        public async Task Emitir_RolNoDocumentadoSeRechaza(string rol)
        {
            using var e = new Escenario();
            e.Usuarios.Roles.Clear();
            e.Usuarios.Roles.Add(rol);

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            });
        }

        [Fact]
        public async Task Firma_NoSeValidaConOtraClave()
        {
            using var e = new Escenario();
            var respuesta = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var parametros = e.Parametros();
            parametros.IssuerSigningKey = new SymmetricSecurityKey(
                RandomNumberGenerator.GetBytes(64));

            Assert.ThrowsAny<SecurityTokenException>(() =>
            {
                new JwtSecurityTokenHandler().ValidateToken(
                    respuesta.Token, parametros, out _);
            });
        }

        [Fact]
        public async Task Emitir_UsaElRelojInyectadoYLaVigenciaConfigurada()
        {
            using var e = new Escenario();
            e.Reloj.Ahora =
                new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var respuesta = await e.Emisor.EmitirAsync(e.UsuarioId, e.SesionId);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(respuesta.Token);

            Assert.Equal(e.Reloj.Ahora.UtcDateTime, jwt.ValidFrom);
            Assert.Equal(e.Reloj.Ahora.AddMinutes(60).UtcDateTime, jwt.ValidTo);
            Assert.Equal(jwt.ValidTo, respuesta.FechaExpiracionUtc);
        }

        private sealed class Escenario : IDisposable
        {
            public int UsuarioId => 15;
            public Guid SesionId { get; } = Guid.NewGuid();
            public OpcionesJwt Opciones { get; }
            public RelojFijo Reloj { get; } = new RelojFijo();
            public SesionesControladas Sesiones { get; }
            public UsuariosControlados Usuarios { get; }
            public EmisorTokenJwt Emisor { get; }

            public Escenario()
            {
                // Clave efimera exclusiva de estas pruebas. Nunca usa User Secrets.
                Opciones = new OpcionesJwt
                {
                    Emisor = "PitStop.Pruebas",
                    Destinatario = "PitStop.API.Pruebas",
                    ClaveBase64 = Convert.ToBase64String(
                        RandomNumberGenerator.GetBytes(64)),
                    MinutosValidez = 60
                };
                Sesiones = new SesionesControladas(UsuarioId, SesionId);
                Usuarios = new UsuariosControlados(new Usuario
                {
                    Id = UsuarioId,
                    Nombre = "Usuario ficticio",
                    Activo = true,
                    PasswordHash = "VALOR_FICTICIO_NO_UTILIZADO"
                });
                Emisor = new EmisorTokenJwt(
                    Usuarios, Sesiones, Options.Create(Opciones), Reloj);
            }

            public TokenValidationParameters Parametros() =>
                new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = Opciones.Emisor,
                    ValidateAudience = true,
                    ValidAudience = Opciones.Destinatario,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Convert.FromBase64String(Opciones.ClaveBase64)),
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };

            public void Dispose() => Usuarios.Dispose();
        }

        private sealed class RelojFijo : TimeProvider
        {
            public DateTimeOffset Ahora { get; set; } = DateTimeOffset.UtcNow;
            public override DateTimeOffset GetUtcNow() => Ahora;
        }

        private sealed class SesionesControladas : IServicioSesiones
        {
            private readonly int _usuarioId;
            private readonly Guid _sesionId;
            public bool Vigente { get; set; } = true;

            public SesionesControladas(int usuarioId, Guid sesionId)
            {
                _usuarioId = usuarioId;
                _sesionId = sesionId;
            }

            public Task<bool> EsValidaAsync(
                Guid sesionId, int usuarioId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(Vigente
                    && usuarioId == _usuarioId && sesionId == _sesionId);

            public Task<Guid> CrearAsync(
                int usuarioId, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<bool> RegistrarActividadAsync(
                Guid sesionId, int usuarioId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task RevocarAsync(
                Guid sesionId, int usuarioId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }

        private sealed class UsuariosControlados : UserManager<Usuario>
        {
            public Usuario? Usuario { get; set; }
            public IList<string> Roles { get; } =
                new List<string> { "Recepcionista" };

            public UsuariosControlados(Usuario usuario)
                : base(
                    new AlmacenNoUtilizado(),
                    Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
                    new PasswordHasher<Usuario>(),
                    Array.Empty<IUserValidator<Usuario>>(),
                    Array.Empty<IPasswordValidator<Usuario>>(),
                    new UpperInvariantLookupNormalizer(),
                    new IdentityErrorDescriber(),
                    new ProveedorVacio(),
                    NullLogger<UserManager<Usuario>>.Instance)
            {
                Usuario = usuario;
            }

            public override Task<Usuario?> FindByIdAsync(string userId) =>
                Task.FromResult(Usuario is not null
                    && Usuario.Id.ToString(CultureInfo.InvariantCulture) == userId
                        ? Usuario : null);

            public override Task<IList<string>> GetRolesAsync(Usuario user) =>
                Task.FromResult(Roles);
        }

        private sealed class ProveedorVacio : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }

        // El gestor controlado sustituye las consultas. El almacen no debe usarse.
        private sealed class AlmacenNoUtilizado : IUserStore<Usuario>
        {
            public void Dispose() { }
            public Task<IdentityResult> CreateAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<IdentityResult> UpdateAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<IdentityResult> DeleteAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<Usuario?> FindByIdAsync(string id, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<Usuario?> FindByNameAsync(string name, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<string> GetUserIdAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<string?> GetUserNameAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task SetUserNameAsync(Usuario user, string? name, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task<string?> GetNormalizedUserNameAsync(Usuario user, CancellationToken ct) =>
                throw new NotSupportedException();
            public Task SetNormalizedUserNameAsync(Usuario user, string? name, CancellationToken ct) =>
                throw new NotSupportedException();
        }
    }
}

