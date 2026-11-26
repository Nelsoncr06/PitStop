using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.DTOs.Reportes;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.CierreApi.M7M8;

public sealed class ReportesTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private const string Prefijo = "/api/reportes/";
    private const string Dia = "?fechaDesde=2024-06-30&fechaHasta=2024-06-30";

    private async Task<T> Leer<T>(string ruta, string token, string periodo = Dia)
    {
        using var r = await entorno.EnviarAsync(HttpMethod.Get, Prefijo + ruta + periodo, jwt: token);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    [Theory]
    [InlineData("ordenes")]
    [InlineData("reparaciones")]
    [InlineData("ingresos-facturados")]
    [InlineData("ingresos-pagados")]
    [InlineData("facturas-pendientes")]
    public async Task PermisosPorReporte(string recurso)
    {
        string url = Prefijo + recurso + Dia;
        Assert.Equal(HttpStatusCode.Unauthorized, await escenario.EstadoAsync(HttpMethod.Get, url));
        foreach (string rol in new[] { "Cliente", "Mecánico", "Administrador", "Recepcionista" })
        {
            var cuenta = await escenario.ActorAsync(rol);
            var esperado = rol is "Administrador" or "Recepcionista" ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
            Assert.Equal(esperado, await escenario.EstadoAsync(HttpMethod.Get, url, token: cuenta.Token));
        }
    }

    [Theory]
    [InlineData("", 400)]
    [InlineData("?fechaDesde=2024-01-01", 400)]
    [InlineData("?fechaDesde=2024-02-01&fechaHasta=2024-01-31", 400)]
    [InlineData("?fechaDesde=2024-01-01&fechaHasta=2025-01-01", 400)]
    [InlineData("?fechaDesde=2024-01-01&fechaHasta=2024-12-31", 200)]
    public async Task ValidaFechas(string consulta, int estado)
    {
        var admin = await escenario.ActorAsync();
        Assert.Equal((HttpStatusCode)estado, await escenario.EstadoAsync(HttpMethod.Get,
            Prefijo + "ordenes" + consulta, token: admin.Token));
    }

    [Fact]
    public async Task CuentaUnaReparacionPorOrdenYExcluyeRepuestos()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ConTrabajoAsync(datos);
        string ruta = $"/api/ordenes/{orden.Id}/detalles";
        foreach (string tipo in new[] { "Servicio", "Servicio", "Repuesto" })
        {
            var linea = EscenarioM3.Linea(tipo);
            Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Post, ruta,
                new { tipo, descripcion = tipo == "Repuesto" ? "Filtro" : "Línea M3",
                    cantidad = linea.Cantidad, precioUnitario = linea.PrecioUnitario }, datos.Autor.Token));
        }

        foreach (string estado in new[] { "En reparación", "Lista para entrega" })
            Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, estado, datos.Autor.Token));
        using var emision = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: datos.Autor.Token);
        emision.EnsureSuccessStatusCode();
        var factura = (await emision.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        using var pago = await entorno.EnviarAsync(HttpMethod.Post, $"/api/facturas/{factura.Id}/pagos",
            new { metodo = "Efectivo", monto = factura.Total }, datos.Autor.Token);
        pago.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "Entregada", datos.Autor.Token));
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.OrdenesTrabajo SET FechaCreacion='2023-08-02T12:00:00', FechaEntrega='2023-08-02T14:00:00'
                WHERE Id={orden.Id};
            """));
        var filas = await Leer<ReparacionFrecuente[]>("reparaciones", datos.Autor.Token,
            "?fechaDesde=2023-08-02&fechaHasta=2023-08-02");
        Assert.Equal(new ReparacionFrecuente(null, "Línea M3", 1), Assert.Single(filas));
        Assert.Empty(await Leer<ReparacionFrecuente[]>("reparaciones", datos.Autor.Token,
            "?fechaDesde=2023-08-03&fechaHasta=2023-08-03"));
    }

    [Fact]
    public async Task ConciliaCincoReportesConDosCobrosIgualesUnaReemisionYUnaPendiente()
    {
        var admin = await escenario.ActorAsync();
        var cliente = await escenario.ClienteAsync(admin.Token);
        async Task<FacturaEmitida> Emitir()
        {
            var v = await escenario.VehiculoAsync(cliente.Id, admin.Token);
            var orden = await escenario.ListaParaEntregaAsync(new EscenarioM3.Datos(admin, cliente, v));
            using var r = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: admin.Token);
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        }

        var original = await Emitir();
        var otra = await Emitir();
        var pendiente = await Emitir();
        foreach (var f in new[] { original, otra })
        {
            using var r = await entorno.EnviarAsync(HttpMethod.Post, $"/api/facturas/{f.Id}/pagos",
                new { metodo = "Efectivo", monto = f.Total }, admin.Token);
            r.EnsureSuccessStatusCode();
        }
        using var reemision = await entorno.EnviarAsync(HttpMethod.Post, $"/api/facturas/{original.Id}/reemision",
            new { motivo = "Reemisión para conciliación" }, admin.Token);
        reemision.EnsureSuccessStatusCode();
        foreach (var f in new[] { original, otra })
            Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(f.OrdenId, "Entregada", admin.Token));

        // Solo el catálogo temporal del fixture. Coloca los hechos a ambos lados de medianoche de Costa Rica.
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.OrdenesTrabajo SET FechaCreacion='2024-06-30T06:00:00'
                WHERE Id IN ({original.OrdenId},{otra.OrdenId},{pendiente.OrdenId});
            UPDATE dbo.OrdenesTrabajo SET FechaEntrega='2024-07-01T05:59:59'
                WHERE Id IN ({original.OrdenId},{otra.OrdenId});
            UPDATE dbo.Facturas SET FechaEmision='2024-06-30T06:00:00'
                WHERE OrdenId IN ({original.OrdenId},{otra.OrdenId},{pendiente.OrdenId});
            UPDATE dbo.Pagos SET FechaPago='2024-07-01T05:59:59' WHERE FacturaId IN ({original.Id},{otra.Id});
            """));
        var ordenes = await Leer<OrdenesPorEstado[]>("ordenes", admin.Token);
        Assert.Contains(ordenes, x => x.Estado == "Entregada" && x.Cantidad == 2);
        Assert.Contains(ordenes, x => x.Estado == "Lista para entrega" && x.Cantidad == 1);
        var reparacion = Assert.Single(await Leer<ReparacionFrecuente[]>("reparaciones", admin.Token));
        Assert.Equal(2L, reparacion.Ordenes);
        Assert.Equal(new IngresoReporte(3, original.Total + otra.Total + pendiente.Total),
            await Leer<IngresoReporte>("ingresos-facturados", admin.Token));
        Assert.Equal(new IngresoReporte(2, original.Total + otra.Total),
            await Leer<IngresoReporte>("ingresos-pagados", admin.Token));
        Assert.Equal(pendiente.Id, Assert.Single(await Leer<FacturaPendienteReporte[]>("facturas-pendientes", admin.Token)).Id);
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.Pagos SET FechaPago='2024-07-01T06:00:00' WHERE FacturaId={otra.Id};
            """));
        Assert.Equal(new IngresoReporte(1, original.Total), await Leer<IngresoReporte>("ingresos-pagados", admin.Token));
        Assert.Equal(new IngresoReporte(1, otra.Total), await Leer<IngresoReporte>("ingresos-pagados", admin.Token,
            "?fechaDesde=2024-07-01&fechaHasta=2024-07-01"));
    }
}
