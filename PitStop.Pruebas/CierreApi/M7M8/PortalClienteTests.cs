using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.CierreApi.M7M8;

public sealed class PortalClienteTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);

    private async Task<JsonElement> Leer(string url, string token)
    {
        using var respuesta = await entorno.EnviarAsync(HttpMethod.Get, url, jwt: token);
        respuesta.EnsureSuccessStatusCode();
        return await respuesta.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<int> Cantidad(string url, string token)
    {
        var json = await Leer(url, token);
        return json.ValueKind == JsonValueKind.Array ? json.GetArrayLength() : json.GetProperty("totalRegistros").GetInt32();
    }

    [Fact]
    public async Task CuentaSinFichaYSesionCerradaEnTodasLasColecciones()
    {
        var cliente = await escenario.ActorAsync("Cliente");
        string[] colecciones = ["/api/vehiculos", "/api/ordenes", "/api/alertas", "/api/facturas"];
        foreach (string ruta in colecciones)
            Assert.Equal(0, await Cantidad(ruta, cliente.Token));
        var datos = await escenario.PrepararAsync();
        string historial = $"/api/vehiculos/{datos.Vehiculo.Id}/historial";
        Assert.Equal(HttpStatusCode.NotFound, await escenario.EstadoAsync(HttpMethod.Get, historial, token: cliente.Token));
        Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Post, "/api/auth/logout", token: cliente.Token));
        foreach (string ruta in colecciones)
            Assert.Equal(HttpStatusCode.Unauthorized, await escenario.EstadoAsync(HttpMethod.Get, ruta, token: cliente.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await escenario.EstadoAsync(HttpMethod.Get, historial, token: cliente.Token));
    }

    [Fact]
    public async Task TransferenciaEInactivacionRespetanPropiedadYDocumentosHistoricos()
    {
        var admin = await escenario.ActorAsync();
        var anterior = await escenario.ActorAsync("Cliente");
        var actual = await escenario.ActorAsync("Cliente");
        var fichaAnterior = await escenario.ClienteAsync(admin.Token, anterior.Id);
        var fichaActual = await escenario.ClienteAsync(admin.Token, actual.Id);
        var vehiculo = await escenario.VehiculoAsync(fichaAnterior.Id, admin.Token);
        var orden = await escenario.ListaParaEntregaAsync(new EscenarioM3.Datos(admin, fichaAnterior, vehiculo));
        var rutaOrden = "/api/ordenes/" + orden.Id;
        Assert.Equal("Lista para entrega", (await Leer(rutaOrden, anterior.Token)).GetProperty("estado").GetString());

        using var emision = await entorno.EnviarAsync(HttpMethod.Post, rutaOrden + "/factura", jwt: admin.Token);
        emision.EnsureSuccessStatusCode();
        var factura = (await emision.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        string rutaFactura = "/api/facturas/" + factura.Id;
        using var pago = await entorno.EnviarAsync(HttpMethod.Post, rutaFactura + "/pagos",
            new { metodo = "Efectivo", monto = factura.Total }, admin.Token);
        pago.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "Entregada", admin.Token));
        Assert.Equal("Entregada", (await Leer(rutaOrden, anterior.Token)).GetProperty("estado").GetString());

        // Una alerta positiva permite detectar que un filtro devolviera siempre vacío.
        string nombre = "M7 " + Guid.NewGuid().ToString("N");
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TiposServicio(Nombre,Categoria,PrecioBase,IntervaloKm,Activo)
                VALUES ({nombre},'Preventivo',1,5000,1);
            DECLARE @tipo int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.AlertasMantenimiento(VehiculoId,TipoServicioId,Estado,KmVencimiento,FechaCalculo)
                VALUES ({vehiculo.Id},@tipo,N'Próximo',1200,SYSUTCDATETIME());
            """));
        string rutaVehiculo = "/api/vehiculos/" + vehiculo.Id;
        string historial = rutaVehiculo + "/historial";
        string alertas = "/api/alertas?vehiculoId=" + vehiculo.Id;
        foreach (string url in new[] { "/api/vehiculos", "/api/ordenes", "/api/facturas", alertas })
        {
            Assert.Equal(1, await Cantidad(url, anterior.Token));
            Assert.Equal(0, await Cantidad(url, actual.Token));
        }
        Assert.Equal(1, await Cantidad(historial, anterior.Token));
        using var transferencia = await entorno.EnviarAsync(HttpMethod.Patch, rutaVehiculo + "/propietario",
            new { clienteId = fichaActual.Id }, admin.Token);
        transferencia.EnsureSuccessStatusCode();

        Assert.Equal(0, await Cantidad("/api/vehiculos", anterior.Token));
        Assert.Equal(1, await Cantidad("/api/vehiculos", actual.Token));
        Assert.Equal(0, await Cantidad(alertas, anterior.Token));
        Assert.Equal(1, await Cantidad(alertas, actual.Token));
        Assert.Equal(1, await Cantidad(historial, anterior.Token));
        Assert.Equal(0, await Cantidad(historial, actual.Token));
        foreach (string url in new[] { rutaOrden, rutaFactura, rutaFactura + "/pdf" })
        {
            Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Get, url, token: anterior.Token));
            Assert.Equal(HttpStatusCode.NotFound, await escenario.EstadoAsync(HttpMethod.Get, url, token: actual.Token));
        }

        foreach (var ficha in new[] { fichaAnterior, fichaActual })
            Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Patch,
                "/api/clientes/" + ficha.Id + "/inactivar", token: admin.Token));
        foreach (var actor in new[] { anterior, actual })
        {
            foreach (string url in new[] { "/api/vehiculos", "/api/ordenes", "/api/facturas", alertas })
                Assert.Equal(0, await Cantidad(url, actor.Token));
            foreach (string url in new[] { rutaVehiculo, historial, rutaOrden, rutaFactura, rutaFactura + "/pdf" })
                Assert.Equal(HttpStatusCode.NotFound, await escenario.EstadoAsync(HttpMethod.Get, url, token: actor.Token));
        }
        Assert.Equal(1, await Cantidad(historial, admin.Token));
    }
}
