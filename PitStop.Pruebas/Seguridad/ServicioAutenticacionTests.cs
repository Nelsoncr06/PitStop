using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;
using Xunit;

namespace PitStop.Pruebas.Seguridad
{
    // UserManager y PasswordHasher reales; almacen, sesiones y emisor controlados.
    // Estas pruebas no comprueban persistencia ni concurrencia de SQL Server.
    public sealed class ServicioAutenticacionTests
    {
        [Fact]
        public async Task Correcta_CreaSesionYDevuelveElToken()
        {
            using var e = new Escenario();
            var token = await e.Servicio.IniciarSesionAsync(e.Solicitud());
            Assert.Same(e.Emisor.Token, token);
            Assert.Equal(1, e.Sesiones.Creadas);
            Assert.Equal(e.Almacen.Usuario.Id, e.Emisor.UsuarioId);
            Assert.Equal(e.Sesiones.Id, e.Emisor.SesionId);
        }

        [Fact]
        public async Task ContrasenaIncorrecta_RegistraFalloSinCrearSesion()
        {
            using var e = new Escenario();
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud("Incorrecta123")));
            Assert.Equal(1, e.Almacen.Usuario.AccessFailedCount);
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task CorreoInexistente_NoCreaSesion()
        {
            using var e = new Escenario();
            var solicitud = e.Solicitud();
            solicitud.Correo = "otro@pitstop.example";
            Assert.Null(await e.Servicio.IniciarSesionAsync(solicitud));
            Assert.Equal(0, e.Sesiones.Creadas);
            Assert.Equal(0, e.Almacen.Usuario.AccessFailedCount);
        }

        [Fact]
        public async Task Inactivo_NoIniciaConContrasenaCorrecta()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.Activo = false;
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task Bloqueado_NoIniciaConContrasenaCorrecta()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10);
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task CincoFallos_AplicanBloqueoDeDiezMinutos()
        {
            using var e = new Escenario();
            var antes = DateTimeOffset.UtcNow.AddMinutes(10);
            for (int intento = 0; intento < 5; intento++)
                Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud("Incorrecta123")));
            var despues = DateTimeOffset.UtcNow.AddMinutes(10);
            Assert.True(await e.Usuarios.IsLockedOutAsync(e.Almacen.Usuario));
            Assert.True(e.Almacen.Usuario.LockoutEnd.HasValue);
            Assert.InRange(e.Almacen.Usuario.LockoutEnd!.Value, antes, despues);
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task BloqueoVencido_PermiteAccesoCorrecto()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.LockoutEnd = DateTimeOffset.UtcNow.AddSeconds(-1);
            Assert.NotNull(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
        }

        [Fact]
        public async Task AccesoCorrecto_ReiniciaElContadorDeFallos()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.AccessFailedCount = 4;
            Assert.NotNull(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Almacen.Usuario.AccessFailedCount);
        }

        [Fact]
        public async Task CuentaSinBloqueoHabilitado_NoInicia()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.LockoutEnabled = false;
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Supervisor")]
        [InlineData("Administrador,Cliente")]
        public async Task RolesNoAdmitidos_NoCreanSesion(string roles)
        {
            using var e = new Escenario();
            e.Almacen.Roles = roles.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task FalloAlGuardarReinicio_NoCreaSesion()
        {
            using var e = new Escenario();
            e.Almacen.Usuario.AccessFailedCount = 1;
            e.Almacen.FallarActualizacion = true;
            Assert.Null(await e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task FalloDelEmisor_RevocaLaSesionYPropagaElError()
        {
            using var e = new Escenario();
            e.Emisor.Fallar = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                e.Servicio.IniciarSesionAsync(e.Solicitud()));
            Assert.Equal(1, e.Sesiones.Creadas);
            Assert.Equal(1, e.Sesiones.Revocadas);
        }

        [Fact]
        public async Task Cancelada_NoCreaSesion()
        {
            using var e = new Escenario();
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                e.Servicio.IniciarSesionAsync(e.Solicitud(), cts.Token));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        [Fact]
        public async Task CorreoToleraEspacios_PeroContrasenaSeConservaExacta()
        {
            using var e = new Escenario();
            var solicitud = e.Solicitud();
            solicitud.Correo = "  usuario@pitstop.example  ";
            Assert.NotNull(await e.Servicio.IniciarSesionAsync(solicitud));
            solicitud.Contrasena += " ";
            Assert.Null(await e.Servicio.IniciarSesionAsync(solicitud));
        }

        [Theory]
        [InlineData("", "ClaveDePrueba123")]
        [InlineData("usuario@pitstop.example", "")]
        [InlineData(" ", " ")]
        public async Task EntradaVacia_NoCreaSesion(string correo, string contrasena)
        {
            using var e = new Escenario();
            Assert.Null(await e.Servicio.IniciarSesionAsync(new LoginSolicitud
                { Correo = correo, Contrasena = contrasena }));
            Assert.Equal(0, e.Sesiones.Creadas);
        }

        private sealed class Escenario : IDisposable
        {
            // Credencial ficticia, exclusiva de las pruebas; no sirve en ninguna BD.
            private const string Contrasena = "ClaveDePrueba123";
            public AlmacenControlado Almacen { get; } = new();
            public SesionesControladas Sesiones { get; } = new();
            public EmisorControlado Emisor { get; } = new();
            public UserManager<Usuario> Usuarios { get; }
            public ServicioAutenticacion Servicio { get; }

            public Escenario()
            {
                var opciones = new IdentityOptions();
                opciones.Lockout.MaxFailedAccessAttempts = 5;
                opciones.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
                var hasher = new PasswordHasher<Usuario>();
                Almacen.Usuario.PasswordHash = hasher.HashPassword(Almacen.Usuario, Contrasena);
                Usuarios = new UserManager<Usuario>(Almacen, Options.Create(opciones), hasher,
                    Array.Empty<IUserValidator<Usuario>>(), Array.Empty<IPasswordValidator<Usuario>>(),
                    new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
                    new ProveedorVacio(), NullLogger<UserManager<Usuario>>.Instance);
                Servicio = new ServicioAutenticacion(Usuarios, Sesiones, Emisor,
                    NullLogger<ServicioAutenticacion>.Instance);
            }
            public LoginSolicitud Solicitud(string? contrasena = null) => new()
                { Correo = "usuario@pitstop.example", Contrasena = contrasena ?? Contrasena };
            public void Dispose() => Usuarios.Dispose();
        }

        private sealed class ProveedorVacio : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }

        private sealed class EmisorControlado : IEmisorToken
        {
            public bool Fallar { get; set; }
            public int UsuarioId { get; private set; }
            public Guid SesionId { get; private set; }
            public TokenAcceso Token { get; } = new() { Token = "token-ficticio-unitario" };
            public Task<TokenAcceso> EmitirAsync(int usuarioId, Guid sesionId, CancellationToken cancellationToken = default)
            {
                if (Fallar) throw new InvalidOperationException("Fallo simulado");
                UsuarioId = usuarioId;
                SesionId = sesionId;
                return Task.FromResult(Token);
            }
        }

        private sealed class SesionesControladas : IServicioSesiones
        {
            public Guid Id { get; } = Guid.NewGuid();
            public int Creadas { get; private set; }
            public int Revocadas { get; private set; }
            public Task<Guid> CrearAsync(int usuarioId, CancellationToken cancellationToken = default)
                { Creadas++; return Task.FromResult(Id); }
            public Task<bool> EsValidaAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                => Task.FromResult(true);
            public Task<bool> RegistrarActividadAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                => Task.FromResult(true);
            public Task RevocarAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                { Revocadas++; return Task.CompletedTask; }
        }

        private sealed class AlmacenControlado : IUserPasswordStore<Usuario>, IUserEmailStore<Usuario>,
            IUserLockoutStore<Usuario>, IUserRoleStore<Usuario>
        {
            public Usuario Usuario { get; } = new()
            {
                Id = 15, Nombre = "Usuario ficticio", Activo = true,
                UserName = "usuario@pitstop.example", NormalizedUserName = "USUARIO@PITSTOP.EXAMPLE",
                Email = "usuario@pitstop.example", NormalizedEmail = "USUARIO@PITSTOP.EXAMPLE",
                LockoutEnabled = true
            };
            public IList<string> Roles { get; set; } = new List<string> { "Recepcionista" };
            public bool FallarActualizacion { get; set; }
            public void Dispose() { }
            public Task<string> GetUserIdAsync(Usuario u, CancellationToken c) => Task.FromResult(u.Id.ToString());
            public Task<string?> GetUserNameAsync(Usuario u, CancellationToken c) => Task.FromResult(u.UserName);
            public Task SetUserNameAsync(Usuario u, string? n, CancellationToken c) { u.UserName = n; return Task.CompletedTask; }
            public Task<string?> GetNormalizedUserNameAsync(Usuario u, CancellationToken c) => Task.FromResult(u.NormalizedUserName);
            public Task SetNormalizedUserNameAsync(Usuario u, string? n, CancellationToken c) { u.NormalizedUserName = n; return Task.CompletedTask; }
            public Task<IdentityResult> CreateAsync(Usuario u, CancellationToken c) => throw new NotSupportedException();
            public Task<IdentityResult> UpdateAsync(Usuario u, CancellationToken c) => Task.FromResult(FallarActualizacion
                ? IdentityResult.Failed(new IdentityError { Code = "ConcurrencyFailure" }) : IdentityResult.Success);
            public Task<IdentityResult> DeleteAsync(Usuario u, CancellationToken c) => throw new NotSupportedException();
            public Task<Usuario?> FindByIdAsync(string id, CancellationToken c) => Task.FromResult<Usuario?>(id == "15" ? Usuario : null);
            public Task<Usuario?> FindByNameAsync(string name, CancellationToken c) => Task.FromResult<Usuario?>(name == Usuario.NormalizedUserName ? Usuario : null);
            public Task SetPasswordHashAsync(Usuario u, string? hash, CancellationToken c) { u.PasswordHash = hash; return Task.CompletedTask; }
            public Task<string?> GetPasswordHashAsync(Usuario u, CancellationToken c) => Task.FromResult(u.PasswordHash);
            public Task<bool> HasPasswordAsync(Usuario u, CancellationToken c) => Task.FromResult(u.PasswordHash != null);
            public Task SetEmailAsync(Usuario u, string? email, CancellationToken c) { u.Email = email; return Task.CompletedTask; }
            public Task<string?> GetEmailAsync(Usuario u, CancellationToken c) => Task.FromResult(u.Email);
            public Task<bool> GetEmailConfirmedAsync(Usuario u, CancellationToken c) => Task.FromResult(u.EmailConfirmed);
            public Task SetEmailConfirmedAsync(Usuario u, bool confirmed, CancellationToken c) { u.EmailConfirmed = confirmed; return Task.CompletedTask; }
            public Task<Usuario?> FindByEmailAsync(string email, CancellationToken c) => Task.FromResult<Usuario?>(email == Usuario.NormalizedEmail ? Usuario : null);
            public Task<string?> GetNormalizedEmailAsync(Usuario u, CancellationToken c) => Task.FromResult(u.NormalizedEmail);
            public Task SetNormalizedEmailAsync(Usuario u, string? email, CancellationToken c) { u.NormalizedEmail = email; return Task.CompletedTask; }
            public Task<DateTimeOffset?> GetLockoutEndDateAsync(Usuario u, CancellationToken c) => Task.FromResult(u.LockoutEnd);
            public Task SetLockoutEndDateAsync(Usuario u, DateTimeOffset? end, CancellationToken c) { u.LockoutEnd = end; return Task.CompletedTask; }
            public Task<int> IncrementAccessFailedCountAsync(Usuario u, CancellationToken c) => Task.FromResult(++u.AccessFailedCount);
            public Task ResetAccessFailedCountAsync(Usuario u, CancellationToken c) { u.AccessFailedCount = 0; return Task.CompletedTask; }
            public Task<int> GetAccessFailedCountAsync(Usuario u, CancellationToken c) => Task.FromResult(u.AccessFailedCount);
            public Task<bool> GetLockoutEnabledAsync(Usuario u, CancellationToken c) => Task.FromResult(u.LockoutEnabled);
            public Task SetLockoutEnabledAsync(Usuario u, bool enabled, CancellationToken c) { u.LockoutEnabled = enabled; return Task.CompletedTask; }
            public Task AddToRoleAsync(Usuario u, string role, CancellationToken c) => throw new NotSupportedException();
            public Task RemoveFromRoleAsync(Usuario u, string role, CancellationToken c) => throw new NotSupportedException();
            public Task<IList<string>> GetRolesAsync(Usuario u, CancellationToken c) => Task.FromResult(Roles);
            public Task<bool> IsInRoleAsync(Usuario u, string role, CancellationToken c) => Task.FromResult(Roles.Contains(role));
            public Task<IList<Usuario>> GetUsersInRoleAsync(string role, CancellationToken c) => throw new NotSupportedException();
        }
    }
}
