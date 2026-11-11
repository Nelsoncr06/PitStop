using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using PitStop.API.Controllers;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.LogicaNegocio.Seguridad;
using Xunit;

namespace PitStop.Pruebas.Seguridad
{
    public sealed class ServicioRenovacionSesionTests
    {
        [Fact]
        public async Task Vigente_EmiteParaLaMismaSesionYDespuesRegistraActividad()
        {
            var e = new Escenario();
            var token = await e.Servicio.RenovarAsync(15, e.Sesiones.Id);
            Assert.Same(e.Emisor.Token, token);
            Assert.Equal(new[] { "validar", "emitir", "actividad" }, e.Pasos.ToArray());
            Assert.Equal(15, e.Emisor.UsuarioId);
            Assert.Equal(e.Sesiones.Id, e.Emisor.SesionId);
            Assert.Equal(1, e.Sesiones.Actividades);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task UsuarioInvalido_NoEmiteNiRenueva(int usuarioId)
        {
            var e = new Escenario();
            Assert.Null(await e.Servicio.RenovarAsync(usuarioId, e.Sesiones.Id));
            Assert.Empty(e.Pasos);
        }

        [Fact]
        public async Task GuidVacio_NoEmiteNiRenueva()
        {
            var e = new Escenario();
            Assert.Null(await e.Servicio.RenovarAsync(15, Guid.Empty));
            Assert.Empty(e.Pasos);
        }

        [Fact]
        public async Task UsuarioAjeno_NoRenueva()
        {
            var e = new Escenario();
            Assert.Null(await e.Servicio.RenovarAsync(16, e.Sesiones.Id));
            Assert.Equal(0, e.Emisor.Emisiones);
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task SesionAjena_NoRenueva()
        {
            var e = new Escenario();
            Assert.Null(await e.Servicio.RenovarAsync(15, Guid.NewGuid()));
            Assert.Equal(0, e.Emisor.Emisiones);
        }

        [Fact]
        public async Task SesionNoVigente_NoEmiteNiReactiva()
        {
            var e = new Escenario();
            e.Sesiones.Vigente = false;
            Assert.Null(await e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(0, e.Emisor.Emisiones);
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task RevocacionDuranteEmision_DescartaTokenSinDevolverlo()
        {
            var e = new Escenario();
            e.Emisor.AlEmitir = () => e.Sesiones.Vigente = false;
            Assert.Null(await e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(1, e.Emisor.Emisiones);
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task VencimientoDuranteEmision_NoReactivaSesion()
        {
            var e = new Escenario();
            e.Sesiones.AceptarActividad = false;
            Assert.Null(await e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task FalloDeEmision_NoActualizaActividad()
        {
            var e = new Escenario();
            e.Emisor.Error = new InvalidOperationException("Fallo simulado");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task EmisorDetectaCierreConcurrente_DevuelveRechazo()
        {
            var e = new Escenario();
            e.Emisor.AlEmitir = () => e.Sesiones.Vigente = false;
            e.Emisor.Error = new InvalidOperationException("Sesion ya cerrada");
            Assert.Null(await e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task ErrorDeInfraestructura_SePropagaSinActualizarActividad()
        {
            var e = new Escenario();
            e.Emisor.Error = new TimeoutException("Fallo simulado");
            await Assert.ThrowsAsync<TimeoutException>(() =>
                e.Servicio.RenovarAsync(15, e.Sesiones.Id));
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task CanceladaAntesDeIniciar_NoEmite()
        {
            var e = new Escenario();
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                e.Servicio.RenovarAsync(15, e.Sesiones.Id, cts.Token));
            Assert.Empty(e.Pasos);
        }

        [Fact]
        public async Task CanceladaDuranteEmision_NoActualizaActividad()
        {
            var e = new Escenario();
            using var cts = new CancellationTokenSource();
            e.Emisor.AlEmitir = () => cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                e.Servicio.RenovarAsync(15, e.Sesiones.Id, cts.Token));
            Assert.Equal(0, e.Sesiones.Actividades);
        }

        [Fact]
        public async Task Controlador_UsaSoloLaIdentidadYDevuelveToken()
        {
            var e = new Escenario();
            var controlador = Controlador(e, true);
            var resultado = Assert.IsType<OkObjectResult>(
                await controlador.Renovar(CancellationToken.None));
            Assert.Same(e.Emisor.Token, resultado.Value);
        }

        [Fact]
        public async Task ControladorSinIdentidad_NoLlamaAlServicio()
        {
            var e = new Escenario();
            var controlador = Controlador(e, false);
            Assert.IsType<UnauthorizedResult>(await controlador.Renovar(CancellationToken.None));
            Assert.Empty(e.Pasos);
        }

        [Fact]
        public async Task ControladorSesionInvalida_Devuelve401()
        {
            var e = new Escenario();
            e.Sesiones.Vigente = false;
            Assert.IsType<UnauthorizedResult>(await Controlador(e, true).Renovar(CancellationToken.None));
        }

        private static RenovacionSesionController Controlador(Escenario e, bool autenticado)
        {
            var identidad = new ClaimsIdentity(new[]
            {
                new Claim("sub", "15"), new Claim("sid", e.Sesiones.Id.ToString("D")),
                new Claim("role", "Recepcionista")
            }, autenticado ? "Bearer" : null);
            return new RenovacionSesionController(e.Servicio,
                NullLogger<RenovacionSesionController>.Instance)
            {
                ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) } }
            };
        }

        private sealed class Escenario
        {
            public List<string> Pasos { get; } = new();
            public SesionesControladas Sesiones { get; }
            public EmisorControlado Emisor { get; }
            public ServicioRenovacionSesion Servicio { get; }
            public Escenario()
            {
                Sesiones = new SesionesControladas(Pasos);
                Emisor = new EmisorControlado(Pasos);
                Servicio = new ServicioRenovacionSesion(Sesiones, Emisor);
            }
        }

        private sealed class SesionesControladas : IServicioSesiones
        {
            private readonly List<string> _pasos;
            public Guid Id { get; } = Guid.NewGuid();
            public bool Vigente { get; set; } = true;
            public bool AceptarActividad { get; set; } = true;
            public int Actividades { get; private set; }
            public SesionesControladas(List<string> pasos) => _pasos = pasos;
            public Task<Guid> CrearAsync(int usuarioId, CancellationToken cancellationToken = default)
                => throw new NotSupportedException("Renovar no crea otra sesion");
            public Task<bool> EsValidaAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _pasos.Add("validar");
                return Task.FromResult(Vigente && sesionId == Id && usuarioId == 15);
            }
            public Task<bool> RegistrarActividadAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _pasos.Add("actividad");
                bool valido = Vigente && AceptarActividad && sesionId == Id && usuarioId == 15;
                if (valido) Actividades++;
                return Task.FromResult(valido);
            }
            public Task RevocarAsync(Guid sesionId, int usuarioId, CancellationToken cancellationToken = default)
                => throw new NotSupportedException("Renovar no revoca otras sesiones");
        }

        private sealed class EmisorControlado : IEmisorToken
        {
            private readonly List<string> _pasos;
            public TokenAcceso Token { get; } = new() { Token = "jwt-ficticio-para-pruebas" };
            public Action? AlEmitir { get; set; }
            public Exception? Error { get; set; }
            public int Emisiones { get; private set; }
            public int UsuarioId { get; private set; }
            public Guid SesionId { get; private set; }
            public EmisorControlado(List<string> pasos) => _pasos = pasos;
            public Task<TokenAcceso> EmitirAsync(int usuarioId, Guid sesionId, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _pasos.Add("emitir");
                Emisiones++;
                UsuarioId = usuarioId;
                SesionId = sesionId;
                AlEmitir?.Invoke();
                if (Error is not null) throw Error;
                return Task.FromResult(Token);
            }
        }
    }
}
