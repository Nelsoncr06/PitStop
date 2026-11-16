using System;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Vehiculos;
using PitStop.LogicaNegocio.Vehiculos;
using Xunit;

namespace PitStop.Pruebas.Vehiculos;

public sealed class VehiculosAnioTests
{
    // Prueba el cambio de año sin modificar el reloj del equipo ni fijar 2027 en producción.
    [Theory]
    [InlineData(2026, 1949, false)]
    [InlineData(2026, 1950, true)]
    [InlineData(2026, 2027, true)]
    [InlineData(2026, 2028, false)]
    [InlineData(2027, 2028, true)]
    public async Task LimiteSuperior_DependeDelAnioDelReloj(int actual, int anio, bool valido)
    {
        var repo = new RepositorioPrueba();
        var servicio = new ServicioVehiculos(repo, new Reloj(actual));
        var s = new CrearVehiculoSolicitud
        {
            Placa = "ABC123", Marca = "Toyota", Modelo = "Echo", Anio = anio,
            Color = "Azul", Combustible = "Gasolina", KilometrajeActual = 0, ClienteId = 1
        };
        if (valido)
        {
            Assert.Equal(anio, (await servicio.CrearAsync(s, 1)).Anio);
            Assert.Equal(1, repo.Llamadas);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ErrorVehiculos>(() => servicio.CrearAsync(s, 1));
            Assert.Equal(MotivoErrorVehiculos.DatosInvalidos, error.Motivo);
            Assert.Equal(0, repo.Llamadas);
        }
    }
    private sealed class Reloj(int anio) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(anio, 6, 1, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
    private sealed class RepositorioPrueba : IVehiculosRepositorio
    {
        public int Llamadas { get; private set; }
        public Task<VehiculoConsulta> CrearAsync(CrearVehiculoSolicitud s, int autorId, CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(new VehiculoConsulta { Id = 1, Anio = s.Anio!.Value });
        }
        public Task<VehiculoConsulta> EditarAsync(int id, EditarVehiculoSolicitud s, int autorId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task InactivarAsync(int id, int autorId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<VehiculoConsulta> TransferirAsync(int id, int clienteId, int autorId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<VehiculoConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PaginaVehiculos> ListarAsync(ConsultaVehiculosSolicitud s, int usuarioId, string rol, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
