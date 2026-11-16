using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;

namespace PitStop.Pruebas.Historial.M4;

public sealed class HistorialM4Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s = new(e);
    private static string Historial(int id, string consulta = "") => "/api/vehiculos/" + id + "/historial" + consulta;
    private async Task<PaginaHistorial> LeerAsync(int id, string token, string consulta = "")
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Historial(id, consulta), null, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<PaginaHistorial>())!;
    }
    private async Task<OrdenConsulta> EntregarAsync(EscenarioM3.Datos d, DateTime? fecha = null, int? mecanicoId = null)
    {
        var o = await s.ListaParaEntregaAsync(d, mecanicoId);
        // Factura/pago solo en el fixture temporal existente, hasta implementar M9.
        await s.FacturaAsync(o.Id, d.Cliente.Id, d.Autor.Id, "Pagada");
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Entregada", d.Autor.Token));
        if (fecha is DateTime f)
            await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET FechaEntrega={f} WHERE Id={o.Id}"));
        return await s.ObtenerAsync(o.Id, d.Autor.Token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token-invalido")]
    public async Task SinSesionValida_401(string? token)
    {
        await e.IniciarAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, await s.EstadoAsync(HttpMethod.Get, Historial(1), null, token));
    }

    [Theory]
    [InlineData("?pagina=0")]
    [InlineData("?pagina=-1")]
    [InlineData("?pagina=2147483648")]
    [InlineData("?pagina=abc")]
    [InlineData("?tamanoPagina=0")]
    [InlineData("?tamanoPagina=-1")]
    [InlineData("?tamanoPagina=101")]
    [InlineData("?tamanoPagina=abc")]
    [InlineData("?fechaDesde=incorrecta")]
    [InlineData("?fechaHasta=2030-02-30")]
    [InlineData("?fechaDesde=2030-02-02&fechaHasta=2030-02-01")]
    [InlineData("?fechaDesde=10000-01-01")]
    public async Task ConsultaInvalida_400(string consulta)
    {
        var d = await s.PrepararAsync();
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Get, Historial(d.Vehiculo.Id, consulta), null, d.Autor.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task IdentificadorNoPositivo_400(int id)
    {
        var a = await s.ActorAsync();
        Assert.Equal(HttpStatusCode.BadRequest, await s.EstadoAsync(HttpMethod.Get, Historial(id), null, a.Token));
    }

    [Fact]
    public async Task VehiculoInexistente_404()
    {
        var a = await s.ActorAsync();
        Assert.Equal(HttpStatusCode.NotFound, await s.EstadoAsync(HttpMethod.Get, Historial(int.MaxValue), null, a.Token));
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    [InlineData("Cliente")]
    public async Task VehiculoVisibleSinServicios_200Vacio(string rol)
    {
        var d = await s.PrepararAsync(); var a = await s.ActorAsync(rol);
        if (rol == "Cliente")
        {
            var c = await s.ClienteAsync(d.Autor.Token, a.Id);
            d = d with { Cliente = c, Vehiculo = await s.VehiculoAsync(c.Id, d.Autor.Token) };
        }
        var p = await LeerAsync(d.Vehiculo.Id, a.Token);
        Assert.Equal(d.Vehiculo.Id, p.VehiculoId); Assert.Empty(p.Elementos);
        Assert.Equal(0, p.TotalRegistros); Assert.Equal(0, p.TotalPaginas);
        Assert.Equal(1, p.Pagina); Assert.Equal(20, p.TamanoPagina);
    }

    [Theory]
    [InlineData("Cliente")]
    [InlineData("Mecánico")]
    public async Task VehiculoAjeno_404AunqueFiltroNoDevuelvaFilas(string rol)
    {
        var d = await s.PrepararAsync(); await EntregarAsync(d);
        var a = await s.ActorAsync(rol);
        Assert.Equal(HttpStatusCode.NotFound, await s.EstadoAsync(HttpMethod.Get,
            Historial(d.Vehiculo.Id, "?fechaHasta=1900-01-01"), null, a.Token));
    }

    [Theory]
    [InlineData("Recibida")]
    [InlineData("En diagnóstico")]
    [InlineData("En reparación")]
    [InlineData("Lista para entrega")]
    [InlineData("Cancelada")]
    public async Task EstadosNoEntregados_NoAparecen(string estado)
    {
        var d = await s.PrepararAsync();
        var o = estado == "Lista para entrega" ? await s.ListaParaEntregaAsync(d) : await s.CrearAsync(d);
        if (estado is "En diagnóstico" or "En reparación")
            Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "En diagnóstico", d.Autor.Token));
        if (estado == "En reparación")
            Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, estado, d.Autor.Token));
        if (estado == "Cancelada")
            Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, estado, d.Autor.Token, "Cancelación de prueba"));
        Assert.Empty((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos);
    }

    [Fact]
    public async Task ApareceAlEntregar_ConservaDetalleM3YFechaUtc()
    {
        var d = await s.PrepararAsync(); var o = await s.ListaParaEntregaAsync(d);
        Assert.Empty((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos);
        Assert.Equal(HttpStatusCode.Conflict, await s.CambiarAsync(o.Id, "Entregada", d.Autor.Token));
        Assert.Empty((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos);
        await s.FacturaAsync(o.Id, d.Cliente.Id, d.Autor.Id, "Pagada", correoFallido: true);
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Entregada", d.Autor.Token));
        var h = Assert.Single((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos);
        Assert.Equal(o.Id, h.Id); Assert.Equal("Entregada", h.Estado);
        Assert.Equal(d.Cliente.Id, h.ClienteId); Assert.Equal(d.Vehiculo.Id, h.VehiculoId);
        Assert.Equal(1.01m, h.Subtotal); Assert.Single(h.Detalles);
        Assert.True(h.FechaEntrega.HasValue); Assert.Equal(DateTimeKind.Utc, h.FechaEntrega.Value.Kind);
        Assert.Equal(h.Subtotal, (await s.ObtenerAsync(o.Id, d.Autor.Token)).Subtotal);
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    public async Task PersonalAutorizado_ConsultaOrdenEntregada(string rol)
    {
        var d = await s.PrepararAsync(); var o = await EntregarAsync(d); var a = await s.ActorAsync(rol);
        Assert.Equal(o.Id, Assert.Single((await LeerAsync(d.Vehiculo.Id, a.Token)).Elementos).Id);
    }

    [Fact]
    public async Task RangoUsaFechaEntrega_NoFechaCreacion()
    {
        var d = await s.PrepararAsync(); var o = await EntregarAsync(d, new DateTime(2030, 2, 1, 12, 0, 0, DateTimeKind.Utc));
        DateTime creada = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET FechaCreacion={creada} WHERE Id={o.Id}"));
        Assert.Single((await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?fechaDesde=2030-02-01&fechaHasta=2030-02-01")).Elementos);
        Assert.Empty((await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?fechaDesde=2030-01-01&fechaHasta=2030-01-01")).Elementos);
    }

    [Theory]
    [InlineData("?fechaDesde=2030-02-01&fechaHasta=2030-02-01", 2)]
    [InlineData("?fechaDesde=2030-02-02", 1)]
    [InlineData("?fechaHasta=2030-01-31", 0)]
    [InlineData("?fechaDesde=0001-01-01&fechaHasta=9999-12-31", 3)]
    public async Task FechasInclusivasYExtremosDeDia(string consulta, int total)
    {
        var d = await s.PrepararAsync();
        DateTime inicio = new(2030, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        await EntregarAsync(d, inicio); await EntregarAsync(d, inicio.AddDays(1).AddTicks(-1)); await EntregarAsync(d, inicio.AddDays(1));
        var p = await LeerAsync(d.Vehiculo.Id, d.Autor.Token, consulta);
        Assert.Equal(total, p.TotalRegistros); Assert.Equal(total, p.Elementos.Count);
    }

    [Fact]
    public async Task OrdenCronologicoPaginacionEmpatesYPaginaEnorme()
    {
        var d = await s.PrepararAsync(); DateTime fecha = new(2030, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        var a = await EntregarAsync(d, fecha.AddDays(-1)); var b = await EntregarAsync(d, fecha); var c = await EntregarAsync(d, fecha);
        var uno = await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?tamanoPagina=2");
        Assert.Equal(new[] { c.Id, b.Id }, uno.Elementos.Select(o => o.Id).ToArray());
        Assert.Equal(3, uno.TotalRegistros); Assert.Equal(2, uno.TotalPaginas);
        var dos = await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?pagina=2&tamanoPagina=2");
        Assert.Equal(a.Id, Assert.Single(dos.Elementos).Id);
        var tres = await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?pagina=3&tamanoPagina=2");
        Assert.Empty(tres.Elementos); Assert.Equal(3, tres.TotalRegistros);
        var enorme = await LeerAsync(d.Vehiculo.Id, d.Autor.Token, "?pagina=2147483647&tamanoPagina=100");
        Assert.Empty(enorme.Elementos); Assert.Equal(3, enorme.TotalRegistros); Assert.Equal(1, enorme.TotalPaginas);
    }

    [Fact]
    public async Task Transferencia_AislaClientesYConservaServiciosPropiosDelAnterior()
    {
        var d = await s.PrepararAsync(); var viejo = await s.ActorAsync("Cliente"); var nuevo = await s.ActorAsync("Cliente");
        var cv = await s.ClienteAsync(d.Autor.Token, viejo.Id); var cn = await s.ClienteAsync(d.Autor.Token, nuevo.Id);
        d = d with { Cliente = cv, Vehiculo = await s.VehiculoAsync(cv.Id, d.Autor.Token) };
        var anterior = await EntregarAsync(d);
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Patch, "/api/vehiculos/" + d.Vehiculo.Id + "/propietario", new { clienteId = cn.Id }, d.Autor.Token));
        Assert.Empty((await LeerAsync(d.Vehiculo.Id, nuevo.Token)).Elementos);
        Assert.Equal(anterior.Id, Assert.Single((await LeerAsync(d.Vehiculo.Id, viejo.Token)).Elementos).Id);
        var actual = await EntregarAsync(d with { Cliente = cn });
        var hv = await LeerAsync(d.Vehiculo.Id, viejo.Token); var hn = await LeerAsync(d.Vehiculo.Id, nuevo.Token);
        Assert.Equal(anterior.Id, Assert.Single(hv.Elementos).Id); Assert.Equal(cv.Id, hv.Elementos[0].ClienteId);
        Assert.Equal(actual.Id, Assert.Single(hn.Elementos).Id); Assert.Equal(cn.Id, hn.Elementos[0].ClienteId);
        Assert.Equal(2, (await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).TotalRegistros);
        using var r = await e.EnviarAsync(HttpMethod.Get, Historial(d.Vehiculo.Id), null, nuevo.Token);
        string json = await r.Content.ReadAsStringAsync(); Assert.DoesNotContain(cv.Nombre, json);
        Assert.DoesNotContain("facturas", json.ToLowerInvariant());
    }

    [Fact]
    public async Task MecanicoVeSoloSusServiciosDelVehiculo()
    {
        var d = await s.PrepararAsync(); var m = await s.ActorAsync("Mecánico"); var otro = await s.ActorAsync("Mecánico");
        var a = await EntregarAsync(d, mecanicoId: m.Id); var b = await EntregarAsync(d, mecanicoId: otro.Id);
        Assert.Equal(a.Id, Assert.Single((await LeerAsync(d.Vehiculo.Id, m.Token)).Elementos).Id);
        Assert.Equal(b.Id, Assert.Single((await LeerAsync(d.Vehiculo.Id, otro.Token)).Elementos).Id);
        Assert.Equal(2, (await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).TotalRegistros);
    }

    [Fact]
    public async Task InactivarVehiculoOCliente_NoBorraHistorial()
    {
        var d = await s.PrepararAsync(); var o = await EntregarAsync(d);
        Assert.Equal(HttpStatusCode.NoContent, await s.EstadoAsync(HttpMethod.Patch, "/api/vehiculos/" + d.Vehiculo.Id + "/inactivar", null, d.Autor.Token));
        Assert.Equal(HttpStatusCode.NoContent, await s.EstadoAsync(HttpMethod.Patch, "/api/clientes/" + d.Cliente.Id + "/inactivar", null, d.Autor.Token));
        Assert.Equal(o.Id, Assert.Single((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos).Id);
    }

    [Fact]
    public async Task LecturasRepetidas_NoCambianOrdenesLineasFacturasNiAuditoria()
    {
        var d = await s.PrepararAsync(); var o = await EntregarAsync(d);
        var antes = await e.LeerAsync(async db => new
        {
            Ordenes = await db.OrdenesTrabajo.CountAsync(), Lineas = await db.OrdenesDetalle.CountAsync(),
            Facturas = await db.Facturas.CountAsync(), Pagos = await db.Pagos.CountAsync(), Auditorias = await db.Bitacoras.CountAsync()
        });
        string original = JsonSerializer.Serialize(await s.ObtenerAsync(o.Id, d.Autor.Token));
        for (int i = 0; i < 3; i++) Assert.Single((await LeerAsync(d.Vehiculo.Id, d.Autor.Token)).Elementos);
        var despues = await e.LeerAsync(async db => new
        {
            Ordenes = await db.OrdenesTrabajo.CountAsync(), Lineas = await db.OrdenesDetalle.CountAsync(),
            Facturas = await db.Facturas.CountAsync(), Pagos = await db.Pagos.CountAsync(), Auditorias = await db.Bitacoras.CountAsync()
        });
        Assert.Equal(antes, despues); Assert.Equal(original, JsonSerializer.Serialize(await s.ObtenerAsync(o.Id, d.Autor.Token)));
    }

    [Fact]
    public async Task ContenidoPorPagina_ReutilizaDetallesYObdInactivosSinMezclarOrdenes()
    {
        var d = await s.PrepararAsync(); var o = await s.ConTrabajoAsync(d);
        // Asociaciones históricas en el fixture temporal; no dependen de nuevas rutas M9.
        var ocupados = await e.LeerAsync(db => db.CodigosOBD.Select(c => c.Codigo).ToArrayAsync());
        string codigo = Enumerable.Range(1000, 9000).Select(n => "P" + n).First(c => !ocupados.Contains(c));
        await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.CodigosOBD(Codigo,Descripcion,Sistema,CausasProbables,Gravedad,Activo) VALUES ({codigo},'Historial M4','Motor','Prueba','Media',0)"));
        int codigoId = await e.LeerAsync(db => db.CodigosOBD.Where(c => c.Codigo == codigo).Select(c => c.Id).SingleAsync());
        await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.OrdenesCodigosOBD(OrdenId,CodigoObdId) VALUES ({o.Id},{codigoId})"));
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Put, Ruta + "/" + o.Id + "/diagnostico", new { observaciones = "Diagnóstico conservado", codigosObdIds = Array.Empty<int>() }, d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea("Repuesto"), d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "En reparación", d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Lista para entrega", d.Autor.Token));
        await s.FacturaAsync(o.Id, d.Cliente.Id, d.Autor.Id, "Pagada");
        Assert.Equal(HttpStatusCode.OK, await s.CambiarAsync(o.Id, "Entregada", d.Autor.Token));
        var otra = await EntregarAsync(d);
        var pagina = await LeerAsync(d.Vehiculo.Id, d.Autor.Token);
        var h = Assert.Single(pagina.Elementos, x => x.Id == o.Id);
        Assert.Equal("Diagnóstico conservado", h.ObservacionesDiagnostico); Assert.Equal("Repuesto", Assert.Single(h.Detalles).Tipo);
        Assert.False(Assert.Single(h.CodigosObd).Activo); Assert.Equal(codigoId, h.CodigosObd[0].Id);
        var h2 = Assert.Single(pagina.Elementos, x => x.Id == otra.Id);
        Assert.Empty(h2.CodigosObd); Assert.NotEqual(h.Detalles[0].Id, h2.Detalles[0].Id);
        Assert.Equal(1.01m, h.Subtotal); Assert.Equal(1.01m, h2.Subtotal);
    }

    [Fact]
    public async Task OtroVehiculo_NoSeIncluyeEnLaPaginaNiEnElConteo()
    {
        var d = await s.PrepararAsync(); var a = await EntregarAsync(d);
        var otro = d with { Vehiculo = await s.VehiculoAsync(d.Cliente.Id, d.Autor.Token) }; await EntregarAsync(otro);
        var p = await LeerAsync(d.Vehiculo.Id, d.Autor.Token);
        Assert.Equal(1, p.TotalRegistros); Assert.Equal(a.Id, Assert.Single(p.Elementos).Id);
    }

    [Fact]
    public async Task SesionCerrada_NoConsultaHistorial()
    {
        var d = await s.PrepararAsync(); var recep = await s.ActorAsync("Recepcionista");
        Assert.Equal(HttpStatusCode.NoContent, await s.EstadoAsync(HttpMethod.Post, "/api/auth/logout", null, recep.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await s.EstadoAsync(HttpMethod.Get, Historial(d.Vehiculo.Id), null, recep.Token));
    }
}
