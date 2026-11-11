using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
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
    // HTTP, MVC, autorizacion y servicio reales. Identidad y repositorio controlados.
    // El esquema de pruebas se registra SOLO en este servidor de pruebas.
    public sealed class UsuariosConsultaHttpTests
    {
        [Theory]
        [InlineData("/api/usuarios")]
        [InlineData("/api/usuarios/1")]
        public async Task SinIdentidad_Devuelve401SinConsultarDatos(string ruta)
        {
            using var e = new Escenario();
            using var respuesta = await e.Cliente.GetAsync(ruta);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            Assert.Equal(0, e.Repositorio.Consultas);
        }

        [Theory]
        [InlineData("Recepcionista", "/api/usuarios")]
        [InlineData("Recepcionista", "/api/usuarios/1")]
        [InlineData("Mecánico", "/api/usuarios")]
        [InlineData("Mecánico", "/api/usuarios/1")]
        [InlineData("Cliente", "/api/usuarios")]
        [InlineData("Cliente", "/api/usuarios/1")]
        public async Task OtroRol_Devuelve403SinConsultarDatos(string rol, string ruta)
        {
            using var e = new Escenario(rol);
            using var respuesta = await e.Cliente.GetAsync(ruta);
            Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
            Assert.Equal(0, e.Repositorio.Consultas);
        }

        [Fact]
        public async Task Administrador_ListaUsuariosIncluidosInactivos()
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal(2, json.RootElement.GetArrayLength());
            Assert.False(json.RootElement[1].GetProperty("activo").GetBoolean());
            Assert.Equal(1, e.Repositorio.Consultas);
        }

        [Fact]
        public async Task Administrador_ObtieneUnUsuario()
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios/1");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal(1, json.RootElement.GetProperty("id").GetInt32());
            Assert.Equal("Administrador", json.RootElement.GetProperty("rol").GetString());
        }

        [Fact]
        public async Task UsuarioInexistente_Devuelve404()
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios/999");
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task IdNoPositivo_Devuelve400AntesDeConsultar(int id)
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync($"/api/usuarios/{id}");
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            Assert.Equal(0, e.Repositorio.Consultas);
        }

        [Fact]
        public async Task RespuestaExponeSoloLosCincoCamposDocumentados()
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios/1");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var campos = json.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(p => p).ToArray();
            Assert.Equal(new[] { "activo", "correo", "id", "nombre", "rol" }, campos);
        }

        [Fact]
        public async Task SinUsuarios_DevuelveListaVacia()
        {
            using var e = new Escenario("Administrador");
            e.Repositorio.Vacio = true;
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal(0, json.RootElement.GetArrayLength());
        }

        [Fact]
        public async Task FalloInterno_Devuelve500SinExponerSuDetalle()
        {
            using var e = new Escenario("Administrador");
            e.Repositorio.Fallar = true;
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios");
            Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
            var cuerpo = await respuesta.Content.ReadAsStringAsync();
            Assert.DoesNotContain("DETALLE_INTERNO_SIMULADO", cuerpo);
            using var json = JsonDocument.Parse(cuerpo);
            Assert.Equal("No se pudo consultar los usuarios.", json.RootElement.GetProperty("title").GetString());
        }

        [Fact]
        public async Task RespuestaAdministrativa_ImpideCache()
        {
            using var e = new Escenario("Administrador");
            using var respuesta = await e.Cliente.GetAsync("/api/usuarios");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.True(respuesta.Headers.CacheControl?.NoStore == true);
        }

        private sealed class Escenario : IDisposable
        {
            public RepositorioControlado Repositorio { get; } = new();
            private readonly TestServer _servidor;
            public HttpClient Cliente { get; }
            public Escenario(string? rol = null)
            {
                _servidor = new TestServer(new WebHostBuilder()
                    .ConfigureServices(s =>
                    {
                        s.AddLogging();
                        s.AddControllers().AddApplicationPart(typeof(UsuariosController).Assembly);
                        s.AddSingleton<IUsuariosConsultaRepositorio>(Repositorio);
                        s.AddScoped<IServicioUsuariosConsulta, ServicioUsuariosConsulta>();
                        s.AddAuthentication("PruebasUsuarios")
                            .AddScheme<AuthenticationSchemeOptions, IdentidadControlada>("PruebasUsuarios", _ => { });
                        s.AddAuthorization();
                    })
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseAuthentication();
                        app.UseAuthorization();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    }));
                Cliente = _servidor.CreateClient();
                if (rol is not null)
                    Cliente.DefaultRequestHeaders.Add("X-Rol-Prueba", rol);
            }
            public void Dispose() { Cliente.Dispose(); _servidor.Dispose(); }
        }

        private sealed class IdentidadControlada : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public IdentidadControlada(IOptionsMonitor<AuthenticationSchemeOptions> opciones,
                ILoggerFactory logger, UrlEncoder encoder) : base(opciones, logger, encoder) { }
            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var rol = Request.Headers["X-Rol-Prueba"].ToString();
                if (string.IsNullOrWhiteSpace(rol))
                    return Task.FromResult(AuthenticateResult.NoResult());
                var identidad = new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, rol)
                }, Scheme.Name);
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                    new ClaimsPrincipal(identidad), Scheme.Name)));
            }
        }

        private sealed class RepositorioControlado : IUsuariosConsultaRepositorio
        {
            public int Consultas { get; private set; }
            public bool Vacio { get; set; }
            public bool Fallar { get; set; }
            private readonly UsuarioConsulta[] _usuarios =
            {
                new() { Id = 1, Nombre = "Administrador ficticio", Correo = "admin@pitstop.example", Rol = "Administrador", Activo = true },
                new() { Id = 2, Nombre = "Recepcion ficticia", Correo = "recepcion@pitstop.example", Rol = "Recepcionista", Activo = false }
            };
            public Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(CancellationToken cancellationToken = default)
            {
                Consultas++;
                if (Fallar) throw new InvalidOperationException("DETALLE_INTERNO_SIMULADO");
                return Task.FromResult<IReadOnlyList<UsuarioConsulta>>(Vacio ? Array.Empty<UsuarioConsulta>() : _usuarios);
            }
            public Task<UsuarioConsulta?> ObtenerAsync(int id, CancellationToken cancellationToken = default)
            {
                Consultas++;
                return Task.FromResult(_usuarios.SingleOrDefault(u => u.Id == id));
            }
        }
    }
}
