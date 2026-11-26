using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PitStop.API.Controllers;
using PitStop.API.Seguridad;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;
using Xunit;

namespace PitStop.Pruebas.Seguridad
{
    public sealed class ProteccionJwtTests
    {
        [Fact]
        public async Task SesionVigenteYRolActual_PermitenContinuarSinRenovar()
        {
            using var e = new Escenario();
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.Null(c.Result);
            Assert.Equal(0, e.Sesiones.Renovaciones);
        }

        [Fact]
        public async Task SesionRevocadaOExpirada_SeRechaza()
        {
            using var e = new Escenario();
            e.Sesiones.Vigente = false;
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task SesionDeOtroUsuario_SeRechaza()
        {
            using var e = new Escenario();
            var c = e.Contexto(usuario: "16");
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task UsuarioInactivo_SeRechaza()
        {
            using var e = new Escenario();
            e.Usuarios.Usuario!.Activo = false;
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task UsuarioInexistente_SeRechaza()
        {
            using var e = new Escenario();
            e.Usuarios.Usuario = null;
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task RolCambiado_InvalidaElTokenAnterior()
        {
            using var e = new Escenario();
            e.Usuarios.Roles.Clear();
            e.Usuarios.Roles.Add("Cliente");
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task MultiplesRolesActuales_SeRechazan()
        {
            using var e = new Escenario();
            e.Usuarios.Roles.Add("Administrador");
            var c = e.Contexto();
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("abc")]
        [InlineData("")]
        public async Task SubInvalido_SeRechaza(string usuario)
        {
            using var e = new Escenario();
            var c = e.Contexto(usuario: usuario);
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Theory]
        [InlineData("Supervisor")]
        [InlineData("mecanico")]
        [InlineData("")]
        public async Task RolNoDocumentado_SeRechaza(string rol)
        {
            using var e = new Escenario();
            var c = e.Contexto(rol: rol);
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task FaltaSid_SeRechaza()
        {
            using var e = new Escenario();
            var c = e.Contexto();
            var i = Assert.IsType<ClaimsIdentity>(c.Principal!.Identity);
            i.RemoveClaim(i.FindFirst("sid")!);
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task SubDuplicado_SeRechaza()
        {
            using var e = new Escenario();
            var c = e.Contexto();
            Assert.IsType<ClaimsIdentity>(c.Principal!.Identity).AddClaim(new Claim("sub", "16"));
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Fact]
        public async Task IdentidadNoAutenticada_SeRechaza()
        {
            using var e = new Escenario();
            var c = e.Contexto();
            c.Principal = new ClaimsPrincipal(new ClaimsIdentity(c.Principal!.Claims));
            await e.Validacion.TokenValidated(c);
            Assert.NotNull(c.Result?.Failure);
        }

        [Theory]
        [InlineData("emisor")]
        [InlineData("destinatario")]
        [InlineData("firma")]
        [InlineData("vencido")]
        [InlineData("futuro")]
        [InlineData("sin-firma")]
        public void ParametrosRechazanTokenInvalido(string defecto)
        {
            using var configuracion = new Configuracion();
            var jwt = configuracion.Emitir(defecto);
            var lector = new JwtSecurityTokenHandler { MapInboundClaims = false };
            Assert.ThrowsAny<SecurityTokenException>(() =>
                lector.ValidateToken(jwt, configuracion.Opciones.TokenValidationParameters, out _));
        }

        [Fact]
        public void ParametrosValidanFirmaYConservanNombreYRol()
        {
            using var c = new Configuracion();
            var identidad = new JwtSecurityTokenHandler { MapInboundClaims = false }
                .ValidateToken(c.Emitir("ninguno"), c.Opciones.TokenValidationParameters, out _);
            Assert.Equal("Usuario ficticio", identidad.Identity!.Name);
            Assert.True(identidad.IsInRole("Recepcionista"));
            Assert.False(c.Opciones.MapInboundClaims);
            Assert.False(c.Opciones.SaveToken);
            Assert.False(c.Opciones.IncludeErrorDetails);
            Assert.Equal(typeof(ValidacionSesionJwt), c.Opciones.EventsType);
        }

        [Fact]
        public void PoliticaPorDefecto_ExigeIdentidadAutenticada()
        {
            using var c = new Configuracion();
            var politica = c.Servicios.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;
            Assert.NotNull(politica);
            Assert.Contains(JwtBearerDefaults.AuthenticationScheme, politica!.AuthenticationSchemes);
            Assert.Contains(politica.Requirements, r => r is
                Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
        }

        [Fact]
        public async Task LogoutRevocaLaSesion_DelTokenAutenticado()
        {
            using var e = new Escenario();
            var c = e.Contexto();
            var controlador = new SesionesController(e.Sesiones)
            {
                ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { User = c.Principal! } }
            };
            Assert.IsType<NoContentResult>(await controlador.Cerrar(CancellationToken.None));
            Assert.Equal(1, e.Sesiones.Revocaciones);
            // La siguiente comprobacion del mismo token ya no admite la sesion.
            var siguiente = e.Contexto();
            await e.Validacion.TokenValidated(siguiente);
            Assert.NotNull(siguiente.Result?.Failure);
        }

        [Fact]
        public async Task LogoutSinIdentidad_NoRevocaSesion()
        {
            using var e = new Escenario();
            var controlador = new SesionesController(e.Sesiones)
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
            Assert.IsType<UnauthorizedResult>(await controlador.Cerrar(CancellationToken.None));
            Assert.Equal(0, e.Sesiones.Revocaciones);
        }

        private sealed class Configuracion : IDisposable
        {
            private readonly OpcionesJwt _jwt = new()
            {
                Emisor = "PitStop.Pruebas", Destinatario = "PitStop.API.Pruebas",
                ClaveBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            };
            public ServiceProvider Servicios { get; }
            public JwtBearerOptions Opciones { get; }
            public Configuracion()
            {
                var servicios = new ServiceCollection();
                servicios.AddLogging();
                servicios.AddSingleton<IOptions<OpcionesJwt>>(Options.Create(_jwt));
                servicios.AgregarSeguridadJwt();
                Servicios = servicios.BuildServiceProvider();
                Opciones = Servicios.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
                    .Get(JwtBearerDefaults.AuthenticationScheme);
            }
            public string Emitir(string defecto)
            {
                var ahora = DateTime.UtcNow;
                var clave = defecto == "firma" ? RandomNumberGenerator.GetBytes(64)
                    : Convert.FromBase64String(_jwt.ClaveBase64);
                var firma = defecto == "sin-firma" ? null : new SigningCredentials(
                    new SymmetricSecurityKey(clave), SecurityAlgorithms.HmacSha256);
                var jwt = new JwtSecurityToken(
                    issuer: defecto == "emisor" ? "Otro" : _jwt.Emisor,
                    audience: defecto == "destinatario" ? "Otro" : _jwt.Destinatario,
                    claims: new[] { new Claim("sub", "15"), new Claim("name", "Usuario ficticio"),
                        new Claim("role", "Recepcionista"), new Claim("sid", Guid.NewGuid().ToString("D")) },
                    notBefore: defecto == "futuro" ? ahora.AddMinutes(10) : ahora.AddMinutes(-20),
                    expires: defecto == "vencido" ? ahora.AddMinutes(-5) : ahora.AddMinutes(60),
                    signingCredentials: firma);
                return new JwtSecurityTokenHandler().WriteToken(jwt);
            }
            public void Dispose() => Servicios.Dispose();
        }

        private sealed class Escenario : IDisposable
        {
            public SesionesControladas Sesiones { get; } = new();
            public UsuariosControlados Usuarios { get; } = new(new Usuario
                { Id = 15, Nombre = "Usuario ficticio", Activo = true });
            public ValidacionSesionJwt Validacion { get; }
            public Escenario() => Validacion = new ValidacionSesionJwt(Sesiones, Usuarios);
            public TokenValidatedContext Contexto(string usuario = "15", string rol = "Recepcionista")
                => new(new DefaultHttpContext(), new AuthenticationScheme("Bearer", null,
                    typeof(JwtBearerHandler)), new JwtBearerOptions())
                {
                    Principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim("sub", usuario), new Claim("sid", Sesiones.Id.ToString("D")),
                        new Claim("role", rol)
                    }, "Bearer", "name", "role"))
                };
            public void Dispose() => Usuarios.Dispose();
        }

        private sealed class SesionesControladas : IServicioSesiones
        {
            public Guid Id { get; } = Guid.NewGuid();
            public bool Vigente { get; set; } = true;
            public int Renovaciones { get; private set; }
            public int Revocaciones { get; private set; }
            public Task<Guid> CrearAsync(int usuarioId, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();
            public Task<bool> EsValidaAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                => Task.FromResult(Vigente && sesionId == Id && usuarioId == 15);
            public Task<bool> RegistrarActividadAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                { Renovaciones++; return Task.FromResult(true); }
            public Task RevocarAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
            {
                if (sesionId != Id || usuarioId != 15) throw new InvalidOperationException();
                Vigente = false;
                Revocaciones++;
                return Task.CompletedTask;
            }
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
