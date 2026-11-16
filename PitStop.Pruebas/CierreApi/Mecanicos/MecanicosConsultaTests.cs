using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.CierreApi.Mecanicos;

public sealed class MecanicosConsultaTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private const string Ruta = "/api/mecanicos";

    [Theory]
    [InlineData("Administrador", 200)]
    [InlineData("Recepcionista", 200)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task AutorizaConsultaPorRol(string rol, int esperado)
    {
        var cuenta = await escenario.ActorAsync(rol);
        Assert.Equal((HttpStatusCode)esperado,
            await escenario.EstadoAsync(HttpMethod.Get, Ruta, token: cuenta.Token));
    }

    [Fact]
    public async Task SoloDevuelveIdYNombreDeMecanicosActivosYExigeSesion()
    {
        var admin = await escenario.ActorAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, await escenario.EstadoAsync(HttpMethod.Get, Ruta));
        var activo = await escenario.ActorAsync("Mecánico");
        var inactivo = await escenario.ActorAsync("Mecánico");
        var cliente = await escenario.ActorAsync("Cliente");
        Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Patch,
            $"/api/usuarios/{inactivo.Id}/inactivar", token: admin.Token));
        using var respuesta = await entorno.EnviarAsync(HttpMethod.Get, Ruta, jwt: admin.Token);
        respuesta.EnsureSuccessStatusCode();
        var filas = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, filas.ValueKind);
        Assert.Contains(filas.EnumerateArray(), x => x.GetProperty("id").GetInt32() == activo.Id);
        Assert.DoesNotContain(filas.EnumerateArray(), x => x.GetProperty("id").GetInt32() == inactivo.Id);
        Assert.DoesNotContain(filas.EnumerateArray(), x => x.GetProperty("id").GetInt32() == cliente.Id);
        Assert.DoesNotContain(filas.EnumerateArray(), x => x.GetProperty("id").GetInt32() == admin.Id);
        foreach (var fila in filas.EnumerateArray())
            Assert.Equal(new[] { "id", "nombre" }, fila.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
    }

    [Fact]
    public async Task RecepcionAsignaUnMecanicoDeLaListaYRechazaSuInactivacionPosterior()
    {
        var admin = await escenario.ActorAsync();
        var recepcion = await escenario.ActorAsync("Recepcionista");
        var mecanico = await escenario.ActorAsync("Mecánico");
        using var consulta = await entorno.EnviarAsync(HttpMethod.Get, Ruta, jwt: recepcion.Token);
        consulta.EnsureSuccessStatusCode();
        var elegido = Assert.Single((await consulta.Content.ReadFromJsonAsync<MecanicoSeleccion[]>())!
            .Where(x => x.Id == mecanico.Id));
        var cliente = await escenario.ClienteAsync(admin.Token);
        var vehiculo = await escenario.VehiculoAsync(cliente.Id, admin.Token);
        var orden = await escenario.CrearAsync(new EscenarioM3.Datos(recepcion, cliente, vehiculo),
            mecanicoId: elegido.Id);
        Assert.Equal(mecanico.Id, orden.MecanicoId);
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "Cancelada", recepcion.Token,
            "Cierre del recorrido de selección"));
        Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Patch,
            $"/api/usuarios/{mecanico.Id}/inactivar", token: admin.Token));
        using var intento = await entorno.EnviarAsync(HttpMethod.Post, "/api/ordenes",
            EscenarioM3.Solicitud(new EscenarioM3.Datos(recepcion, cliente, vehiculo), mecanicoId: elegido.Id),
            recepcion.Token);
        Assert.Equal(HttpStatusCode.BadRequest, intento.StatusCode);
    }
}
