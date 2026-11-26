using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Pruebas.Administracion;
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;

namespace PitStop.Pruebas.Ordenes.M3;

public sealed class ImportesFacturablesM3Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s = new(e);
    private const decimal MaximoSubtotal = 4999999999.99m;

    [Theory]
    [InlineData("100000", "100000")]
    [InlineData("1.50", "3333333333.33")]
    public async Task ProductoORedondeoFueraDeLimite_NoGuardaLineaNiAuditoria(string cantidad, string precio)
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        var cultura = System.Globalization.CultureInfo.InvariantCulture;
        var b = Linea(cantidad: decimal.Parse(cantidad, cultura), precio: decimal.Parse(precio, cultura));
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", b, d.Autor.Token));
        var actual = await s.ObtenerAsync(o.Id, d.Autor.Token);
        Assert.Empty(actual.Detalles); Assert.Equal(0m, actual.Subtotal);
        Assert.Equal(0, await s.LogsAsync(o.Id, "Agregar línea de orden"));
        Assert.Equal("En diagnóstico", actual.Estado);
    }

    [Fact]
    public async Task VariasLineasValidasIndividualmente_NoExcedenCapacidadAcumulada()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 1m, precio: 2500000000m), d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 1m, precio: 2500000000m), d.Autor.Token));
        var actual = await s.ObtenerAsync(o.Id, d.Autor.Token);
        Assert.Single(actual.Detalles); Assert.Equal(2500000000m, actual.Subtotal);
        Assert.Equal(1, await s.LogsAsync(o.Id, "Agregar línea de orden"));
    }

    [Fact]
    public async Task LimiteExactoYLineaSinCosto_AdmitidosAntesDeListaSinCambiarIva()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        string ivaAntes = await e.LeerAsync(db => db.Configuraciones.Where(c => c.Clave == "IVA_PORCENTAJE").Select(c => c.Valor).SingleAsync());
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 1m, precio: MaximoSubtotal), d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 0.01m, precio: 0m), d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 1m, precio: 0.01m), d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "En reparación", d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Lista para entrega", d.Autor.Token));
        var actual = await s.ObtenerAsync(o.Id, d.Autor.Token);
        Assert.Equal(MaximoSubtotal, actual.Subtotal); Assert.Equal(2, actual.Detalles.Count);
        Assert.True(actual.Subtotal * 2m <= 9999999999.99m);
        Assert.Equal(ivaAntes, await e.LeerAsync(db => db.Configuraciones.Where(c => c.Clave == "IVA_PORCENTAJE").Select(c => c.Valor).SingleAsync()));
    }

    [Fact]
    public async Task Editar_SustituyeImporteAnteriorYRevierteUnNuevoExceso()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(cantidad: 1m, precio: 2000000000m), d.Autor.Token));
        int lineaId = (await s.ObtenerAsync(o.Id, d.Autor.Token)).Detalles[0].Id;
        var valida = Linea(cantidad: 1m, precio: MaximoSubtotal);
        for (int i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Put, Ruta + "/" + o.Id + "/detalles/" + lineaId, valida, d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Put, Ruta + "/" + o.Id + "/detalles/" + lineaId, Linea(cantidad: 1m, precio: 5000000000m), d.Autor.Token));
        var actual = await s.ObtenerAsync(o.Id, d.Autor.Token);
        Assert.Single(actual.Detalles); Assert.Equal(MaximoSubtotal, actual.Subtotal);
        Assert.Equal(1, await s.LogsAsync(o.Id, "Editar línea de orden"));
    }

    [Fact]
    public async Task ImporteDeOtraOrden_NoSeSumaEnLaValidacion()
    {
        var d = await s.PrepararAsync(); var uno = await s.ConTrabajoAsync(d);
        var otro = d with { Vehiculo = await s.VehiculoAsync(d.Cliente.Id, d.Autor.Token) };
        var dos = await s.ConTrabajoAsync(otro);
        foreach (int id in new[] { uno.Id, dos.Id })
            Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + id + "/detalles", Linea(cantidad: 1m, precio: MaximoSubtotal), d.Autor.Token));
        Assert.Equal(MaximoSubtotal, (await s.ObtenerAsync(uno.Id, d.Autor.Token)).Subtotal);
        Assert.Equal(MaximoSubtotal, (await s.ObtenerAsync(dos.Id, d.Autor.Token)).Subtotal);
    }

    [Fact]
    public async Task DatosPreviosExcesivos_NoLleganAListaYAdmitenCorreccionEnReparacion()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        // Solo fixture SQL temporal: representa datos anteriores a esta corrección.
        await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.OrdenesDetalle(OrdenId,Tipo,Descripcion,Cantidad,PrecioUnitario)
              VALUES ({o.Id},'Servicio','Dato previo de prueba',100000,100000);
            """));
        int id = (await s.ObtenerAsync(o.Id, d.Autor.Token)).Detalles[0].Id;
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "En reparación", d.Autor.Token));
        int auditorias = await s.LogsAsync(o.Id, "Cambiar estado de orden");
        Assert.Equal(HttpStatusCode.Conflict, await s.CambiarAsync(o.Id, "Lista para entrega", d.Autor.Token));
        Assert.Equal("En reparación", (await s.ObtenerAsync(o.Id, d.Autor.Token)).Estado);
        Assert.Equal(auditorias, await s.LogsAsync(o.Id, "Cambiar estado de orden"));
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Put, Ruta + "/" + o.Id + "/detalles/" + id, Linea(cantidad: 100000m, precio: 1000m), d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Lista para entrega", d.Autor.Token));
    }

    [Fact]
    public async Task AltasConcurrentes_NoSuperanElSubtotalEntreAmbas()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        var b = Linea(cantidad: 1m, precio: 2500000000m);
        var estados = await Task.WhenAll(
            s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", b, d.Autor.Token),
            s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", b, d.Autor.Token));
        Assert.Equal(1, estados.Count(c => c == HttpStatusCode.OK));
        Assert.Equal(1, estados.Count(c => c == HttpStatusCode.BadRequest));
        Assert.Single((await s.ObtenerAsync(o.Id, d.Autor.Token)).Detalles);
        Assert.Equal(1, await s.LogsAsync(o.Id, "Agregar línea de orden"));
    }
}
