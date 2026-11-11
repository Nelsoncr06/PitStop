using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PitStop.API.Controllers;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Usuarios;
using Xunit;

namespace PitStop.Pruebas.Usuarios
{
    // HTTP, validacion, autorizacion y servicio reales; persistencia controlada.
    public sealed class UsuariosAltaHttpTests
    {
        [Fact]
        public async Task SinIdentidad_Devuelve401SinEscribir()
        {
            using var e = new Escenario(null);
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        [Theory]
        [InlineData("Recepcionista")]
        [InlineData("Mecánico")]
        [InlineData("Cliente")]
        public async Task OtrosRoles_Devuelven403SinEscribir(string rol)
        {
            using var e = new Escenario(rol);
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        [Theory]
        [InlineData("Administrador")]
        [InlineData("Recepcionista")]
        [InlineData("Mecánico")]
        [InlineData("Cliente")]
        public async Task Administrador_CreaCadaRolCon201YLocation(string rol)
        {
            using var e = new Escenario();
            var solicitud = Valida();
            solicitud.Rol = rol;
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", solicitud);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            Assert.EndsWith("/api/usuarios/42", r.Headers.Location!.ToString());
            using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            Assert.Equal(rol, json.RootElement.GetProperty("rol").GetString());
            Assert.True(json.RootElement.GetProperty("activo").GetBoolean());
            Assert.Equal(15, e.Repositorio.AutorId);
        }

        [Theory]
        [InlineData("nombre")]
        [InlineData("correo")]
        [InlineData("rol")]
        [InlineData("corta")]
        [InlineData("sin-letras")]
        [InlineData("sin-numeros")]
        public async Task DatosInvalidos_Devuelven400SinEscribir(string defecto)
        {
            using var e = new Escenario();
            var s = Valida();
            switch (defecto)
            {
                case "nombre": s.Nombre = " "; break;
                case "correo": s.Correo = "correo-invalido"; break;
                case "rol": s.Rol = "Supervisor"; break;
                case "corta": s.Contrasena = "Ab12"; break;
                case "sin-letras": s.Contrasena = "123456789"; break;
                case "sin-numeros": s.Contrasena = "SoloLetras"; break;
            }
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", s);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        [Fact]
        public async Task CuerpoVacio_Devuelve400()
        {
            using var e = new Escenario();
            using var r = await e.Cliente.PostAsync("/api/usuarios",
                new StringContent("{}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        [Fact]
        public async Task CorreoDuplicado_Devuelve409()
        {
            using var e = new Escenario();
            e.Repositorio.Resultado = ResultadoCreacionUsuario.Duplicado();
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        }

        [Fact]
        public async Task IdentidadSinDatosDeSesion_Devuelve401()
        {
            using var e = new Escenario();
            e.Cliente.DefaultRequestHeaders.Add("X-Sin-Sid-Prueba", "1");
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        [Fact]
        public async Task AutorDelBody_NoSustituyeLaIdentidad()
        {
            using var e = new Escenario();
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", new
            {
                nombre = "Prueba", correo = "nuevo@pitstop.example", rol = "Cliente",
                contrasena = "ClaveFicticia123", administradorId = 999
            });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            Assert.Equal(15, e.Repositorio.AutorId);
        }

        [Fact]
        public async Task RespuestaNoExponeContrasenaNiHash()
        {
            using var e = new Escenario();
            var s = Valida();
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", s);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            var cuerpo = await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain(s.Contrasena, cuerpo);
            using var json = JsonDocument.Parse(cuerpo);
            Assert.Equal(new[] { "activo", "correo", "id", "nombre", "rol" },
                json.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
        }

        [Fact]
        public async Task PerdidaDePermisoDetectadaEnPersistencia_Devuelve403()
        {
            using var e = new Escenario();
            e.Repositorio.Resultado = ResultadoCreacionUsuario.NoAutorizado();
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }

        [Fact]
        public async Task RechazoDeIdentity_Devuelve400()
        {
            using var e = new Escenario();
            e.Repositorio.Resultado = ResultadoCreacionUsuario.Invalido("Datos inválidos.");
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }

        [Fact]
        public async Task FalloInterno_Devuelve500SinDetalle()
        {
            using var e = new Escenario();
            e.Repositorio.Fallar = true;
            using var r = await e.Cliente.PostAsJsonAsync("/api/usuarios", Valida());
            Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
            Assert.DoesNotContain("DETALLE_INTERNO_SIMULADO", await r.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task ServicioNormalizaNombreYCorreo_SinAlterarContrasena()
        {
            using var e = new Escenario();
            var s = Valida();
            s.Nombre = "  Nombre ficticio  ";
            s.Correo = "  nuevo@pitstop.example  ";
            var resultado = await new ServicioCreacionUsuarios(e.Repositorio).CrearAsync(s, 15);
            Assert.Equal(EstadoCreacionUsuario.Creado, resultado.Estado);
            Assert.Equal("Nombre ficticio", e.Repositorio.Ultima!.Nombre);
            Assert.Equal("nuevo@pitstop.example", e.Repositorio.Ultima.Correo);
            Assert.Equal(s.Contrasena, e.Repositorio.Ultima.Contrasena);
        }

        [Fact]
        public async Task ServicioSinAutorValido_NoEscribe()
        {
            using var e = new Escenario();
            var resultado = await new ServicioCreacionUsuarios(e.Repositorio).CrearAsync(Valida(), 0);
            Assert.Equal(EstadoCreacionUsuario.NoAutorizado, resultado.Estado);
            Assert.Equal(0, e.Repositorio.Llamadas);
        }

        private static CrearUsuarioSolicitud Valida() => new()
        {
            Nombre = "Usuario ficticio", Correo = "nuevo@pitstop.example",
            Rol = "Cliente", Contrasena = "ClaveFicticia123"
        };

        private sealed class Escenario : IDisposable
        {
            public RepositorioControlado Repositorio { get; } = new();
            private readonly TestServer _servidor;
            public HttpClient Cliente { get; }
            public Escenario(string? rol = "Administrador")
            {
                _servidor = new TestServer(new WebHostBuilder()
                    .ConfigureServices(s =>
                    {
                        s.AddLogging();
                        s.AddControllers().AddApplicationPart(typeof(UsuariosAltaController).Assembly);
                        s.AddSingleton<IUsuariosCreacionRepositorio>(Repositorio);
                        s.AddScoped<IServicioCreacionUsuarios, ServicioCreacionUsuarios>();
                        s.AddAuthentication("AltaPruebas").AddScheme<AuthenticationSchemeOptions,
                            IdentidadControlada>("AltaPruebas", _ => { });
                        s.AddAuthorization();
                    })
                    .Configure(app =>
                    {
                        app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
                        app.UseEndpoints(e => e.MapControllers());
                    }));
                Cliente = _servidor.CreateClient();
                if (rol is not null) Cliente.DefaultRequestHeaders.Add("X-Rol-Prueba", rol);
            }
            public void Dispose() { Cliente.Dispose(); _servidor.Dispose(); }
        }

        private sealed class IdentidadControlada : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public IdentidadControlada(IOptionsMonitor<AuthenticationSchemeOptions> o,
                ILoggerFactory l, UrlEncoder e) : base(o, l, e) { }
            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var rol = Request.Headers["X-Rol-Prueba"].ToString();
                if (string.IsNullOrWhiteSpace(rol)) return Task.FromResult(AuthenticateResult.NoResult());
                var claims = new System.Collections.Generic.List<Claim>
                { new("sub", "15"), new("role", rol) };
                if (!Request.Headers.ContainsKey("X-Sin-Sid-Prueba"))
                    claims.Add(new Claim("sid", "df112df4-fbab-49b7-972f-d1de204063dc"));
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name, "name", "role"));
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
            }
        }

        private sealed class RepositorioControlado : IUsuariosCreacionRepositorio
        {
            public int Llamadas { get; private set; }
            public int AutorId { get; private set; }
            public CrearUsuarioSolicitud? Ultima { get; private set; }
            public ResultadoCreacionUsuario? Resultado { get; set; }
            public bool Fallar { get; set; }
            public Task<ResultadoCreacionUsuario> CrearAsync(CrearUsuarioSolicitud s, int administradorId,
                CancellationToken cancellationToken = default)
            {
                Llamadas++; AutorId = administradorId; Ultima = s;
                if (Fallar) throw new InvalidOperationException("DETALLE_INTERNO_SIMULADO");
                return Task.FromResult(Resultado ?? ResultadoCreacionUsuario.Creado(new UsuarioConsulta
                { Id = 42, Nombre = s.Nombre, Correo = s.Correo, Rol = s.Rol, Activo = true }));
            }
        }
    }
}
