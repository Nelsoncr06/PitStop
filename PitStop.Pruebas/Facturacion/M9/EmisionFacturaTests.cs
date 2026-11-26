using System;
using System.Globalization;
using System.Linq;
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

namespace PitStop.Pruebas.Facturacion.M9;

public sealed class EmisionFacturaTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private static string Ruta(int id) => $"/api/ordenes/{id}/factura";

    [Fact]
    public async Task RecepcionEmiteElEjemploDocumentadoYCambiosPosterioresConservanElOriginal()
    {
        var datos = await escenario.PrepararAsync();
        var recepcion = await escenario.ActorAsync("Recepcionista");
        var orden = await escenario.ConTrabajoAsync(datos);
        var token = datos.Autor.Token;
        await ConfigurarAsync(token, 13m, "Taller de prueba");
        foreach (var linea in new[] { EscenarioM3.Linea(cantidad: 1, precio: 25000),
            EscenarioM3.Linea("Repuesto", 4, 6500), EscenarioM3.Linea("Repuesto", 1, 8000) })
        {
            Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Post,
                $"/api/ordenes/{orden.Id}/detalles", linea, token));
        }
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "En reparación", token));
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "Lista para entrega", token));

        using var respuesta = await entorno.EnviarAsync(HttpMethod.Post, Ruta(orden.Id), null, recepcion.Token);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var emitida = (await respuesta.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        Assert.Equal("Pendiente", emitida.Estado);
        Assert.Equal(59000m, emitida.Subtotal);
        Assert.Equal(7670m, emitida.MontoIva);
        Assert.Equal(66670m, emitida.Total);
        Assert.Equal(3, emitida.Lineas.Count);
        Assert.Matches(@"^PIT-[0-9]{6,16}$", emitida.Numero);

        await ConfigurarAsync(token, 7m, "Taller editado");
        await entorno.LeerAsync(db => db.Clientes.Where(c => c.Id == datos.Cliente.Id)
            .ExecuteUpdateAsync(p => p.SetProperty(c => c.Correo, "otro@pitstop.example").SetProperty(c => c.Nombre, "Actualizado")));
        var factura = await entorno.LeerAsync(db => db.Facturas.SingleAsync(f => f.Id == emitida.Id));
        Assert.Equal(recepcion.Id, factura.EmitidaPorId);
        var copia = JsonSerializer.Deserialize<CabeceraEmision>(factura.DatosEmisionJson!);
        Assert.Equal(emitida.Cabecera, copia);
        Assert.Equal("Taller de prueba", copia!.DatosTaller);
        Assert.Equal(datos.Cliente.Correo, copia.Correo);
        Assert.Equal(datos.Cliente.Nombre, copia.Nombre);
        Assert.Equal(13m, factura.PorcentajeIva);
        Assert.Equal(emitida.Total, factura.Total);
        var importes = await entorno.LeerAsync(db => db.FacturasDetalle.Where(l => l.FacturaId == factura.Id)
            .OrderBy(l => l.Id).Select(l => l.TotalLinea).ToArrayAsync());
        Assert.Equal(new[] { 25000m, 26000m, 8000m }, importes);
        Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == factura.Id)));
        Assert.False(await entorno.LeerAsync(db => db.EnviosCorreo.AnyAsync(p => p.FacturaId == factura.Id)));
        Assert.Equal(HttpStatusCode.Conflict, await escenario.CambiarAsync(orden.Id, "Entregada", token));
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task EmisionExigePermisoAntesDeConsultarLaOrden(string? rol, int esperado)
    {
        await entorno.IniciarAsync();
        string? token = rol == null ? null : (await escenario.ActorAsync(rol)).Token;
        Assert.Equal((HttpStatusCode)esperado, await escenario.EstadoAsync(HttpMethod.Post, Ruta(int.MaxValue), token: token));
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(2147483647, 404)]
    public async Task IdentificadoresInvalidosOInexistentes(int id, int esperado)
    {
        var admin = await escenario.ActorAsync();
        Assert.Equal((HttpStatusCode)esperado, await escenario.EstadoAsync(HttpMethod.Post, Ruta(id), token: admin.Token));
    }

    [Theory]
    [InlineData("Recibida")]
    [InlineData("sin líneas")]
    [InlineData("correo inválido")]
    [InlineData("Pagada")]
    public async Task OrdenNoFacturableNoCreaFactura(string caso)
    {
        var datos = await escenario.PrepararAsync();
        var orden = caso == "Recibida" ? await escenario.CrearAsync(datos) : await escenario.ListaParaEntregaAsync(datos);
        if (caso == "sin líneas")
            await entorno.LeerAsync(db => db.OrdenesDetalle.Where(l => l.OrdenId == orden.Id).ExecuteDeleteAsync());
        if (caso == "correo inválido")
            await entorno.LeerAsync(db => db.Clientes.Where(c => c.Id == datos.Cliente.Id)
                .ExecuteUpdateAsync(p => p.SetProperty(c => c.Correo, "invalido")));
        if (caso == "Pagada")
            await escenario.FacturaAsync(orden.Id, datos.Cliente.Id, datos.Autor.Id, "Pagada");
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Post, Ruta(orden.Id), token: datos.Autor.Token));
        Assert.Equal(caso == "Pagada" ? 1 : 0, await entorno.LeerAsync(db => db.Facturas.CountAsync(f => f.OrdenId == orden.Id)));
    }

    [Fact]
    public async Task DobleEmisionConcurrenteCreaUnaFacturaUnDetalleYUnaBitacora()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        Task<HttpStatusCode> Emitir() => escenario.EstadoAsync(HttpMethod.Post, Ruta(orden.Id), token: datos.Autor.Token);
        var resultados = await Task.WhenAll(Emitir(), Emitir());
        Assert.Contains(HttpStatusCode.Created, resultados);
        Assert.Contains(HttpStatusCode.Conflict, resultados);
        int id = await entorno.LeerAsync(db => db.Facturas.Where(f => f.OrdenId == orden.Id).Select(f => f.Id).SingleAsync());
        var linea = await entorno.LeerAsync(db => db.FacturasDetalle.SingleAsync(l => l.FacturaId == id));
        Assert.Equal(1.01m, linea.TotalLinea);
        Assert.Equal(1, await entorno.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Factura"
            && b.EntidadId == id && b.Accion == "Emitir factura")));
    }

    [Fact]
    public async Task OrdenesDiferentesRecibenNumerosConsecutivos()
    {
        var datos = await escenario.PrepararAsync();
        var otra = datos with { Vehiculo = await escenario.VehiculoAsync(datos.Cliente.Id, datos.Autor.Token) };
        var primera = await escenario.ListaParaEntregaAsync(datos);
        var segunda = await escenario.ListaParaEntregaAsync(otra);
        var estados = await Task.WhenAll(new[] { primera.Id, segunda.Id }.Select(id =>
            escenario.EstadoAsync(HttpMethod.Post, Ruta(id), token: datos.Autor.Token)));
        Assert.All(estados, x => Assert.Equal(HttpStatusCode.Created, x));
        var numeros = await entorno.LeerAsync(db => db.Facturas.Where(f => f.OrdenId == primera.Id || f.OrdenId == segunda.Id)
            .Select(f => f.Numero).ToArrayAsync());
        var sufijos = numeros.Select(n => long.Parse(n[4..], CultureInfo.InvariantCulture)).OrderBy(n => n).ToArray();
        Assert.Equal(sufijos[0] + 1, sufijos[1]);
    }

    [Fact]
    public async Task FalloAntesDelCommitRevierteCabeceraLineasBitacoraYPermiteReintentar()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        entorno.Fallo.Accion = "Emitir factura";
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, await escenario.EstadoAsync(HttpMethod.Post,
                Ruta(orden.Id), token: datos.Autor.Token));
            Assert.True(entorno.Fallo.BitacoraVisible);
            Assert.False(await entorno.LeerAsync(db => db.Facturas.AnyAsync(f => f.OrdenId == orden.Id)));
            Assert.False(await entorno.LeerAsync(db => db.FacturasDetalle.AnyAsync(l => l.FacturaId == entorno.Fallo.EntidadId)));
            Assert.False(await entorno.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == entorno.Fallo.BitacoraId)));
        }
        finally { entorno.Fallo.Accion = null; }
        Assert.Equal(HttpStatusCode.Created, await escenario.EstadoAsync(HttpMethod.Post, Ruta(orden.Id), token: datos.Autor.Token));
    }

    [Fact]
    public async Task TransferenciaConservaClienteHistoricoYRedondeoDelIvaAlCentavo()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        var nuevoCliente = await escenario.ClienteAsync(datos.Autor.Token);
        Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Patch,
            $"/api/vehiculos/{datos.Vehiculo.Id}/propietario", new { clienteId = nuevoCliente.Id }, datos.Autor.Token));
        await ConfigurarAsync(datos.Autor.Token, 50m, "Taller de prueba");
        using var respuesta = await entorno.EnviarAsync(HttpMethod.Post, Ruta(orden.Id), null, datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var emitida = (await respuesta.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        Assert.Equal(datos.Cliente.Id, emitida.ClienteId);
        Assert.Equal(datos.Cliente.Identificacion, emitida.Cabecera.Identificacion);
        Assert.Equal(1.01m, emitida.Subtotal);
        Assert.Equal(0.51m, emitida.MontoIva);
        Assert.Equal(1.52m, emitida.Total);
    }

    [Fact]
    public async Task SerieIncluyeLaUltimaAnuladaYRespetaFacturaHeredadaSinCabecera()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        int anterior = await escenario.FacturaAsync(orden.Id, datos.Cliente.Id, datos.Autor.Id, "Anulada");
        await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == anterior)
            .ExecuteUpdateAsync(p => p.SetProperty(f => f.Numero, "PIT-1234500000000000")));
        using var respuesta = await entorno.EnviarAsync(HttpMethod.Post, Ruta(orden.Id), null, datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var emitida = (await respuesta.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        Assert.Equal("PIT-1234500000000001", emitida.Numero);
        var historica = await entorno.LeerAsync(db => db.Facturas.SingleAsync(f => f.Id == anterior));
        Assert.Equal("Anulada", historica.Estado);
        Assert.Null(historica.DatosEmisionJson);
    }

    private async Task ConfigurarAsync(string token, decimal iva, string taller)
    {
        Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Patch, "/api/configuracion",
            new { ivaPorcentaje = iva, datosTaller = taller }, token));
    }
}
