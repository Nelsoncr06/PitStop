using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PitStop.Datos.Contexto;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;
using Xunit;

namespace PitStop.Pruebas.Seguridad
{
    [CollectionDefinition("Sesiones SQL", DisableParallelization = true)]
    public class SesionesSqlColeccion
    {
    }

    // Integracion real: servicio -> repositorio EF -> SQL Server.
    // Solo se permite la base local de pruebas. Cada escenario hace ROLLBACK.
    [Collection("Sesiones SQL")]
    public class ServicioSesionesIntegracionTests
    {
        [Fact]
        public async Task Crear_GuardaUsuarioFechasYRevocacionVacia()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            var sesion = await e.ObtenerAsync(id);

            Assert.NotEqual(Guid.Empty, id);
            Assert.Equal(e.UsuarioId, sesion.UsuarioId);
            Assert.Equal(e.Reloj.Ahora.UtcDateTime, sesion.FechaCreacionUtc);
            Assert.Equal(sesion.FechaCreacionUtc, sesion.UltimaActividadUtc);
            Assert.Null(sesion.FechaRevocacionUtc);
        }

        [Fact]
        public async Task Crear_DosSesionesTienenIdentificadoresDistintos()
        {
            await using var e = await Escenario.CrearAsync();
            Guid primera = await e.Servicio.CrearAsync(e.UsuarioId);
            Guid segunda = await e.Servicio.CrearAsync(e.UsuarioId);

            Assert.NotEqual(primera, segunda);
            Assert.True(await e.Servicio.EsValidaAsync(primera, e.UsuarioId));
            Assert.True(await e.Servicio.EsValidaAsync(segunda, e.UsuarioId));
        }

        [Theory]
        [InlineData(3599, true)]
        [InlineData(3600, false)]
        [InlineData(3601, false)]
        public async Task Validar_RespetaElLimiteDeSesentaMinutos(
            int segundos, bool esperada)
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            e.Reloj.Avanzar(TimeSpan.FromSeconds(segundos));

            bool valida = await e.Servicio.EsValidaAsync(id, e.UsuarioId);

            Assert.Equal(esperada, valida);
        }

        [Fact]
        public async Task Validar_NoRenuevaLaUltimaActividad()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            DateTime inicial = e.Reloj.Ahora.UtcDateTime;
            e.Reloj.Avanzar(TimeSpan.FromMinutes(30));

            Assert.True(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
            Assert.Equal(inicial, (await e.ObtenerAsync(id)).UltimaActividadUtc);

            e.Reloj.Avanzar(TimeSpan.FromMinutes(30));
            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
        }

        [Fact]
        public async Task Actividad_AntesDelLimiteProlongaLaSesion()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            e.Reloj.Avanzar(TimeSpan.FromMinutes(59));
            DateTime renovada = e.Reloj.Ahora.UtcDateTime;

            Assert.True(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));
            Assert.Equal(renovada, (await e.ObtenerAsync(id)).UltimaActividadUtc);

            e.Reloj.Avanzar(TimeSpan.FromMinutes(59));
            Assert.True(await e.Servicio.EsValidaAsync(id, e.UsuarioId));

            e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
        }

        [Theory]
        [InlineData(3600)]
        [InlineData(3601)]
        public async Task Actividad_NoReactivaUnaSesionVencida(int segundos)
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            DateTime inicial = e.Reloj.Ahora.UtcDateTime;
            e.Reloj.Avanzar(TimeSpan.FromSeconds(segundos));

            Assert.False(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));
            Assert.Equal(inicial, (await e.ObtenerAsync(id)).UltimaActividadUtc);
            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
        }

        [Fact]
        public async Task Revocar_InvalidaSinEliminarNiPermitirRenovacion()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            DateTime actividadInicial = e.Reloj.Ahora.UtcDateTime;
            e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
            DateTime cierre = e.Reloj.Ahora.UtcDateTime;

            await e.Servicio.RevocarAsync(id, e.UsuarioId);

            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
            e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            Assert.False(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));

            var sesion = await e.ObtenerAsync(id);
            Assert.Equal((DateTime?)cierre, sesion.FechaRevocacionUtc);
            Assert.Equal(actividadInicial, sesion.UltimaActividadUtc);
        }

        [Fact]
        public async Task Revocar_RepetidoConservaLaPrimeraFecha()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            await e.Servicio.RevocarAsync(id, e.UsuarioId);
            DateTime? primera = (await e.ObtenerAsync(id)).FechaRevocacionUtc;

            e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
            await e.Servicio.RevocarAsync(id, e.UsuarioId);

            Assert.NotNull(primera);
            Assert.Equal(primera, (await e.ObtenerAsync(id)).FechaRevocacionUtc);
        }

        [Fact]
        public async Task Revocar_NoInvalidaLaOtraSesionDelMismoUsuario()
        {
            await using var e = await Escenario.CrearAsync();
            Guid primera = await e.Servicio.CrearAsync(e.UsuarioId);
            Guid segunda = await e.Servicio.CrearAsync(e.UsuarioId);

            await e.Servicio.RevocarAsync(primera, e.UsuarioId);

            Assert.False(await e.Servicio.EsValidaAsync(primera, e.UsuarioId));
            Assert.True(await e.Servicio.EsValidaAsync(segunda, e.UsuarioId));
        }

        [Fact]
        public async Task UsuarioAjeno_NoPuedeValidarRenovarNiRevocar()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            DateTime inicial = e.Reloj.Ahora.UtcDateTime;
            e.Reloj.Avanzar(TimeSpan.FromMinutes(10));

            Assert.False(await e.Servicio.EsValidaAsync(id, e.OtroUsuarioId));
            Assert.False(await e.Servicio.RegistrarActividadAsync(id, e.OtroUsuarioId));
            await e.Servicio.RevocarAsync(id, e.OtroUsuarioId);

            var sesion = await e.ObtenerAsync(id);
            Assert.Null(sesion.FechaRevocacionUtc);
            Assert.Equal(inicial, sesion.UltimaActividadUtc);
            Assert.True(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
        }

        [Fact]
        public async Task SesionInexistente_SeRechazaYCerrarNoInsertaNada()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = Guid.NewGuid();
            int antes = await e.Contexto.SesionesUsuario.CountAsync();

            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
            Assert.False(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));
            await e.Servicio.RevocarAsync(id, e.UsuarioId);

            Assert.Equal(antes, await e.Contexto.SesionesUsuario.CountAsync());
        }

        [Fact]
        public async Task GuidVacio_SeRechazaSinModificarRegistros()
        {
            await using var e = await Escenario.CrearAsync();
            int antes = await e.Contexto.SesionesUsuario.CountAsync();

            Assert.False(await e.Servicio.EsValidaAsync(Guid.Empty, e.UsuarioId));
            Assert.False(await e.Servicio.RegistrarActividadAsync(Guid.Empty, e.UsuarioId));
            await e.Servicio.RevocarAsync(Guid.Empty, e.UsuarioId);

            Assert.Equal(antes, await e.Contexto.SesionesUsuario.CountAsync());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task UsuarioNoPositivo_SeRechaza(int usuarioId)
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            {
                await e.Servicio.CrearAsync(usuarioId);
            });
            Assert.False(await e.Servicio.EsValidaAsync(id, usuarioId));
            Assert.False(await e.Servicio.RegistrarActividadAsync(id, usuarioId));
            await e.Servicio.RevocarAsync(id, usuarioId);
            Assert.True(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
        }

        [Fact]
        public async Task UsuarioInactivo_NoValidaNiRenuevaUnaSesionExistente()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);

            await e.Contexto.Users.Where(u => u.Id == e.UsuarioId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(u => u.Activo, false));

            Assert.False(await e.Servicio.EsValidaAsync(id, e.UsuarioId));
            Assert.False(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));
            // El estado Activo se recupera con el ROLLBACK del escenario.
        }

        [Fact]
        public async Task Crear_UsuarioInactivoNoGeneraSesion()
        {
            await using var e = await Escenario.CrearAsync();
            int antes = await e.Contexto.SesionesUsuario.CountAsync();

            await e.Contexto.Users.Where(u => u.Id == e.UsuarioId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(u => u.Activo, false));

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Servicio.CrearAsync(e.UsuarioId);
            });
            Assert.Equal(antes, await e.Contexto.SesionesUsuario.CountAsync());
        }

        [Fact]
        public async Task Crear_UsuarioInexistenteNoGeneraSesion()
        {
            await using var e = await Escenario.CrearAsync();
            const int inexistente = int.MaxValue;
            Assert.False(await e.Contexto.Users.AnyAsync(u => u.Id == inexistente));
            int antes = await e.Contexto.SesionesUsuario.CountAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await e.Servicio.CrearAsync(inexistente);
            });
            Assert.Equal(antes, await e.Contexto.SesionesUsuario.CountAsync());
        }

        [Fact]
        public async Task ActividadRetrasada_NoHaceRetrocederLaFecha()
        {
            await using var e = await Escenario.CrearAsync();
            Guid id = await e.Servicio.CrearAsync(e.UsuarioId);
            DateTimeOffset inicio = e.Reloj.Ahora;
            e.Reloj.Avanzar(TimeSpan.FromMinutes(20));
            Assert.True(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));
            DateTime fechaMasReciente = (await e.ObtenerAsync(id)).UltimaActividadUtc;

            // Simula una solicitud que capturo un instante anterior.
            // No simula dos conexiones ejecutandose al mismo tiempo.
            e.Reloj.Ahora = inicio.AddMinutes(10);
            Assert.True(await e.Servicio.RegistrarActividadAsync(id, e.UsuarioId));

            Assert.Equal(fechaMasReciente,
                (await e.ObtenerAsync(id)).UltimaActividadUtc);
        }

        [Fact]
        public async Task FinalizarEscenario_RevierteLasSesionesCreadas()
        {
            Guid id;
            await using (var e = await Escenario.CrearAsync())
            {
                id = await e.Servicio.CrearAsync(e.UsuarioId);
                Assert.True(await e.Contexto.SesionesUsuario.AnyAsync(s => s.Id == id));
            }

            await using var contexto = CrearContextoSeguro();
            Assert.False(await contexto.SesionesUsuario.AnyAsync(s => s.Id == id));
        }

        private static PitStopDbContext CrearContextoSeguro()
        {
            string conexion = Environment.GetEnvironmentVariable(
                "PITSTOP_TEST_CONNECTION")
                ?? throw new InvalidOperationException(
                    "Define PITSTOP_TEST_CONNECTION antes de ejecutar las pruebas.");

            var datos = new SqlConnectionStringBuilder(conexion);
            if (!string.Equals(datos.InitialCatalog, "PitStopDB_Pruebas",
                    StringComparison.OrdinalIgnoreCase)
                || !string.Equals(datos.DataSource, @"(localdb)\MSSQLLocalDB",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Estas pruebas solo admiten (localdb)\\MSSQLLocalDB -> PitStopDB_Pruebas.");
            }

            return new PitStopDbContext(
                new DbContextOptionsBuilder<PitStopDbContext>()
                    .UseSqlServer(conexion).Options);
        }

        private sealed class RelojPruebas : TimeProvider
        {
            // Instante fijo simulado, independiente de la fecha del equipo.
            public DateTimeOffset Ahora { get; set; } =
                new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow() => Ahora;

            public void Avanzar(TimeSpan intervalo) => Ahora += intervalo;
        }

        private sealed class Escenario : IAsyncDisposable
        {
            public PitStopDbContext Contexto { get; }
            public RelojPruebas Reloj { get; } = new RelojPruebas();
            public ServicioSesiones Servicio { get; }
            public int UsuarioId { get; }
            public int OtroUsuarioId { get; }

            private readonly IDbContextTransaction _transaccion;

            private Escenario(
                PitStopDbContext contexto, IDbContextTransaction transaccion,
                int usuarioId, int otroUsuarioId)
            {
                Contexto = contexto;
                _transaccion = transaccion;
                UsuarioId = usuarioId;
                OtroUsuarioId = otroUsuarioId;
                Servicio = new ServicioSesiones(
                    new SesionesRepositorio(contexto), Reloj);
            }

            public static async Task<Escenario> CrearAsync()
            {
                var contexto = CrearContextoSeguro();
                try
                {
                    var migraciones = await contexto.Database.GetAppliedMigrationsAsync();
                    if (!migraciones.Any(m =>
                        m.EndsWith("_AgregarSesionesUsuario", StringComparison.Ordinal)))
                    {
                        throw new InvalidOperationException(
                            "Falta aplicar AgregarSesionesUsuario en la base de pruebas.");
                    }

                    // Identidades ya sembradas; no dependemos de IDs concretos.
                    var usuarios = await contexto.Users.AsNoTracking()
                        .Where(u => u.Email == "recepcion.demo@pitstop.example"
                            || u.Email == "mecanico1.demo@pitstop.example")
                        .ToListAsync();

                    if (usuarios.Count != 2 || usuarios.Any(u => !u.Activo))
                    {
                        throw new InvalidOperationException(
                            "Se necesitan las cuentas activas de recepcion.demo y mecanico1.demo.");
                    }

                    int usuarioId = usuarios.Single(u =>
                        u.Email == "recepcion.demo@pitstop.example").Id;
                    int otroUsuarioId = usuarios.Single(u =>
                        u.Email == "mecanico1.demo@pitstop.example").Id;

                    var transaccion = await contexto.Database.BeginTransactionAsync();
                    return new Escenario(
                        contexto, transaccion, usuarioId, otroUsuarioId);
                }
                catch
                {
                    await contexto.DisposeAsync();
                    throw;
                }
            }

            public Task<SesionUsuario> ObtenerAsync(Guid id) =>
                Contexto.SesionesUsuario.AsNoTracking().SingleAsync(s => s.Id == id);

            public async ValueTask DisposeAsync()
            {
                try
                {
                    await _transaccion.RollbackAsync();
                }
                finally
                {
                    await _transaccion.DisposeAsync();
                    await Contexto.DisposeAsync();
                }
            }
        }
    }
}

