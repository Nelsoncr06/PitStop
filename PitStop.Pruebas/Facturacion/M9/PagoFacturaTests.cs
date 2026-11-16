using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.LogicaNegocio.Facturacion;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.Facturacion.M9;

public sealed class PagoFacturaTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private static string Ruta(int id) => $"/api/facturas/{id}/pagos";

    private async Task<FacturaEmitida> EmitirAsync(EscenarioM3.Datos datos)
    {
        var orden = await escenario.ListaParaEntregaAsync(datos);
        using var r = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<FacturaEmitida>())!;
    }

    private async Task<PagoRegistrado> PagarAsync(FacturaEmitida factura, string token,
        string metodo = "Efectivo", string? referencia = null)
    {
        using var r = await entorno.EnviarAsync(HttpMethod.Post, Ruta(factura.Id),
            new { metodo, monto = factura.Total, referencia }, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<PagoRegistrado>())!;
    }

    [Theory]
    [InlineData("Efectivo", null)]
    [InlineData("Tarjeta", "RF16-TARJETA")]
    [InlineData("Transferencia", "RF16-TRANSFERENCIA")]
    public async Task RecepcionRegistraPagoCompletoAutorFechaYEnvioPendiente(string metodo, string? referencia)
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var recepcion = await escenario.ActorAsync("Recepcionista");
        var antes = DateTime.UtcNow;
        var pago = await PagarAsync(factura, recepcion.Token, metodo, referencia);
        Assert.Equal(factura.Id, pago.FacturaId);
        Assert.Equal(factura.Numero, pago.NumeroFactura);
        Assert.Equal("Pagada", pago.EstadoFactura);
        Assert.Equal(factura.Total, pago.Monto);
        Assert.Equal(metodo, pago.Metodo);
        Assert.Equal(referencia, pago.Referencia);
        Assert.Equal(recepcion.Id, pago.RegistradoPorId);
        Assert.InRange(pago.FechaPago, antes, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, pago.FechaPago.Kind);
        Assert.NotNull(pago.EnvioCorreoId);
        Assert.Equal("Pendiente", pago.EstadoEnvio);
        // Otro DbContext comprueba que la transacción ya quedó confirmada y recuperable.
        var envio = await entorno.LeerAsync(db => db.EnviosCorreo.SingleAsync(e => e.FacturaId == factura.Id));
        Assert.Equal(pago.EnvioCorreoId, envio.Id);
        Assert.Equal(factura.Cabecera.Correo, envio.Destino);
        Assert.Equal(0, envio.Intentos);
        Assert.Null(envio.FechaUltimoIntento);
        Assert.Equal(pago.FechaPago, envio.CreadoEn);
        Assert.False(await entorno.LeerAsync(db => db.IntentosEnvioCorreo.AnyAsync(i => i.EnvioCorreoId == envio.Id)));
        Assert.Equal(1, await entorno.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Factura"
            && b.EntidadId == factura.Id && b.Accion == "Registrar pago" && b.UsuarioId == recepcion.Id)));
        Assert.Equal("Lista para entrega", (await escenario.ObtenerAsync(factura.OrdenId, datos.Autor.Token)).Estado);
        var actual = await entorno.LeerAsync(db => db.Facturas.SingleAsync(f => f.Id == factura.Id));
        Assert.Equal(factura.Total, actual.Total);
        Assert.Equal(factura.PorcentajeIva, actual.PorcentajeIva);
    }

    [Theory]
    [InlineData("monto diferente")]
    [InlineData("monto negativo")]
    [InlineData("tres decimales")]
    [InlineData("sin monto")]
    [InlineData("metodo invalido")]
    [InlineData("tarjeta sin referencia")]
    [InlineData("transferencia con espacios")]
    [InlineData("fecha del cliente")]
    public async Task DatosInvalidosNoAlteranFacturaNiCreanPagoOEnvio(string caso)
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var body = new Dictionary<string, object?> { ["metodo"] = "Efectivo", ["monto"] = factura.Total };
        switch (caso)
        {
            case "monto diferente": body["monto"] = factura.Total + 0.01m; break;
            case "monto negativo": body["monto"] = -1m; break;
            case "tres decimales": body["monto"] = 1.001m; break;
            case "sin monto": body.Remove("monto"); break;
            case "metodo invalido": body["metodo"] = "Credito"; break;
            case "tarjeta sin referencia": body["metodo"] = "Tarjeta"; break;
            case "transferencia con espacios": body["metodo"] = "Transferencia"; body["referencia"] = "  "; break;
            case "fecha del cliente": body["fechaPago"] = "2020-01-01T00:00:00Z"; break;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id), body, datos.Autor.Token));
        Assert.Equal("Pendiente", await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == factura.Id).Select(f => f.Estado).SingleAsync()));
        Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == factura.Id)));
        Assert.False(await entorno.LeerAsync(db => db.EnviosCorreo.AnyAsync(e => e.FacturaId == factura.Id)));
        Assert.False(await entorno.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Entidad == "Factura"
            && b.EntidadId == factura.Id && b.Accion == "Registrar pago")));
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task ExigeSesionYRolAntesDeConsultarLaFactura(string? rol, int codigo)
    {
        await entorno.IniciarAsync();
        var token = rol is null ? null : (await escenario.ActorAsync(rol)).Token;
        Assert.Equal((HttpStatusCode)codigo, await escenario.EstadoAsync(HttpMethod.Post, Ruta(int.MaxValue),
            new { metodo = "Efectivo", monto = 1m }, token));
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(int.MaxValue, 404)]
    public async Task ValidaIdentificador(int id, int codigo)
    {
        var admin = await escenario.ActorAsync();
        Assert.Equal((HttpStatusCode)codigo, await escenario.EstadoAsync(HttpMethod.Post, Ruta(id),
            new { metodo = "Efectivo", monto = 1m }, admin.Token));
    }

    [Fact]
    public async Task DosPagosSimultaneosEquivalentesConservanUnSoloPagoEnvioYBitacora()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var resultados = await Task.WhenAll(PagarAsync(factura, datos.Autor.Token), PagarAsync(factura, datos.Autor.Token));
        Assert.Equal(resultados[0], resultados[1]);
        Assert.Equal(1, await entorno.LeerAsync(db => db.Pagos.CountAsync(p => p.FacturaId == factura.Id)));
        Assert.Equal(1, await entorno.LeerAsync(db => db.EnviosCorreo.CountAsync(e => e.FacturaId == factura.Id)));
        Assert.Equal(1, await entorno.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Factura"
            && b.EntidadId == factura.Id && b.Accion == "Registrar pago")));
    }

    [Fact]
    public async Task DosMetodosConcurrentesSoloConfirmanElPrimero()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var respuestas = await Task.WhenAll(
            escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id), new { metodo = "Efectivo", monto = factura.Total }, datos.Autor.Token),
            escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id), new { metodo = "Tarjeta", monto = factura.Total, referencia = "RF16-T" }, datos.Autor.Token));
        Assert.Contains(HttpStatusCode.OK, respuestas);
        Assert.Contains(HttpStatusCode.Conflict, respuestas);
        Assert.Equal(1, await entorno.LeerAsync(db => db.Pagos.CountAsync(p => p.FacturaId == factura.Id)));
        Assert.Equal(1, await entorno.LeerAsync(db => db.EnviosCorreo.CountAsync(e => e.FacturaId == factura.Id)));
    }

    [Fact]
    public async Task FalloDespuesDelGuardadoReviertePagoEstadoEnvioYBitacora()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        entorno.Fallo.Accion = "Registrar pago";
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, await escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id),
                new { metodo = "Efectivo", monto = factura.Total }, datos.Autor.Token));
            Assert.True(entorno.Fallo.BitacoraVisible);
            Assert.Equal("Pendiente", await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == factura.Id).Select(f => f.Estado).SingleAsync()));
            Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == factura.Id)));
            Assert.False(await entorno.LeerAsync(db => db.EnviosCorreo.AnyAsync(e => e.FacturaId == factura.Id)));
            Assert.False(await entorno.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == entorno.Fallo.BitacoraId)));
        }
        finally { entorno.Fallo.Accion = null; }
        Assert.Equal("Pagada", (await PagarAsync(factura, datos.Autor.Token)).EstadoFactura);
    }

    [Fact]
    public async Task PagoPermiteEntregaYReintentoConservaElEnvioFallido()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var original = await PagarAsync(factura, datos.Autor.Token, "Tarjeta", "REF-ORIGINAL");
        // Se prepara el estado que dejaría el futuro proceso SMTP. RF-16 no ejecuta SMTP.
        await entorno.LeerAsync(db => db.EnviosCorreo.Where(e => e.Id == original.EnvioCorreoId)
            .ExecuteUpdateAsync(p => p.SetProperty(e => e.Estado, "Fallido").SetProperty(e => e.Intentos, 1)));
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(factura.OrdenId, "Entregada", datos.Autor.Token));
        var repetido = await PagarAsync(factura, datos.Autor.Token, "Tarjeta", "  REF-ORIGINAL  ");
        Assert.Equal(original.Id, repetido.Id);
        Assert.Equal(original.FechaPago, repetido.FechaPago);
        Assert.Equal(original.EnvioCorreoId, repetido.EnvioCorreoId);
        Assert.Equal("Fallido", repetido.EstadoEnvio);
        Assert.Equal(1, await entorno.LeerAsync(db => db.EnviosCorreo.CountAsync(e => e.FacturaId == factura.Id)));
        Assert.Equal(1, await entorno.LeerAsync(db => db.EnviosCorreo.Where(e => e.FacturaId == factura.Id).Select(e => e.Intentos).SingleAsync()));
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id),
            new { metodo = "Tarjeta", monto = factura.Total, referencia = "OTRA-REFERENCIA" }, datos.Autor.Token));
    }

    [Fact]
    public async Task TransferenciaYCambioDeCorreoConservanElDestinoDeLaFacturaEmitida()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var nuevo = await escenario.ClienteAsync(datos.Autor.Token);
        Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Patch, $"/api/vehiculos/{datos.Vehiculo.Id}/propietario",
            new { clienteId = nuevo.Id }, datos.Autor.Token));
        await entorno.LeerAsync(db => db.Clientes.Where(c => c.Id == datos.Cliente.Id)
            .ExecuteUpdateAsync(p => p.SetProperty(c => c.Correo, "actualizado@pitstop.example")));
        var pago = await PagarAsync(factura, datos.Autor.Token);
        Assert.Equal(factura.Cabecera.Correo, await entorno.LeerAsync(db => db.EnviosCorreo.Where(e => e.Id == pago.EnvioCorreoId)
            .Select(e => e.Destino).SingleAsync()));
    }

    [Fact]
    public async Task FacturaAnteriorSinCabeceraAdmitePagoConElCorreoDelClienteHistorico()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        int id = await escenario.FacturaAsync(orden.Id, datos.Cliente.Id, datos.Autor.Id, "Pendiente");
        using var r = await entorno.EnviarAsync(HttpMethod.Post, Ruta(id), new { metodo = "Efectivo", monto = 1.01m }, datos.Autor.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Null(await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == id).Select(f => f.DatosEmisionJson).SingleAsync()));
        Assert.Equal(datos.Cliente.Correo, await entorno.LeerAsync(db => db.EnviosCorreo.Where(e => e.FacturaId == id).Select(e => e.Destino).SingleAsync()));
    }

    [Fact]
    public async Task PagoDeUnaFacturaAnuladaImpideCobrarOtraFacturaDeLaMismaOrden()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ListaParaEntregaAsync(datos);
        int anterior = await escenario.FacturaAsync(orden.Id, datos.Cliente.Id, datos.Autor.Id, "Pagada");
        await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == anterior).ExecuteUpdateAsync(p => p.SetProperty(f => f.Estado, "Anulada")));
        using var emitida = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, emitida.StatusCode);
        var nueva = (await emitida.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Post, Ruta(nueva.Id),
            new { metodo = "Efectivo", monto = nueva.Total }, datos.Autor.Token));
        Assert.True(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == anterior)));
        Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == nueva.Id)));
    }

    [Theory]
    [InlineData("Anulada")]
    [InlineData("Pagada")]
    public async Task EstadoIncompatibleSinPagoNoGeneraMovimientos(string estado)
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == factura.Id).ExecuteUpdateAsync(p => p.SetProperty(f => f.Estado, estado)));
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id),
            new { metodo = "Efectivo", monto = factura.Total }, datos.Autor.Token));
        Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == factura.Id)));
    }

    [Fact]
    public async Task ServicioRevalidaCuentaInactivaAunqueSeOmitaElMiddleware()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var recepcion = await escenario.ActorAsync("Recepcionista");
        Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Patch,
            $"/api/usuarios/{recepcion.Id}/inactivar", token: datos.Autor.Token));
        var error = await Assert.ThrowsAsync<ErrorAdministracion>(() => entorno.LeerAsync(db =>
            new ServicioFacturacion(new FacturasRepositorio(db, new UsuariosConsultaRepositorio(db)),
                new OrdenesRepositorio(db, new UsuariosConsultaRepositorio(db), new ClientesConsultaRepositorio(db),
                    new VehiculosRepositorio(db, TimeProvider.System), new CatalogosRepositorio(db, TimeProvider.System), TimeProvider.System),
                new ClientesConsultaRepositorio(db), new ConfiguracionTallerRepositorio(db, TimeProvider.System), TimeProvider.System)
            .RegistrarPagoAsync(factura.Id, new RegistrarPagoSolicitud { Metodo = "Efectivo", Monto = factura.Total }, recepcion.Id, default)));
        Assert.Equal(MotivoAdministracion.SinPermiso, error.Motivo);
        Assert.False(await entorno.LeerAsync(db => db.Pagos.AnyAsync(p => p.FacturaId == factura.Id)));
    }

    [Fact]
    public async Task TotalCeroConLineasSinCostoAdmiteSuPagoExacto()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ConTrabajoAsync(datos);
        Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/detalles",
            EscenarioM3.Linea(cantidad: 1m, precio: 0m), datos.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "En reparación", datos.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(orden.Id, "Lista para entrega", datos.Autor.Token));
        using var r = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var factura = (await r.Content.ReadFromJsonAsync<FacturaEmitida>())!;
        Assert.Equal(0m, factura.Total);
        var pago = await PagarAsync(factura, datos.Autor.Token);
        Assert.Equal(0m, pago.Monto);
        Assert.Equal("Pagada", pago.EstadoFactura);
    }

    [Fact]
    public async Task EntregaConcurrenteConPagoRespetaLaFacturaConfirmada()
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var resultados = await Task.WhenAll(
            escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id), new { metodo = "Efectivo", monto = factura.Total }, datos.Autor.Token),
            escenario.CambiarAsync(factura.OrdenId, "Entregada", datos.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, resultados[0]);
        Assert.Contains(resultados[1], new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
        Assert.Equal("Pagada", await entorno.LeerAsync(db => db.Facturas.Where(f => f.Id == factura.Id).Select(f => f.Estado).SingleAsync()));
        if (resultados[1] == HttpStatusCode.Conflict)
            Assert.Equal(HttpStatusCode.OK, await escenario.CambiarAsync(factura.OrdenId, "Entregada", datos.Autor.Token));
        Assert.Equal("Entregada", (await escenario.ObtenerAsync(factura.OrdenId, datos.Autor.Token)).Estado);
    }

    [Theory]
    [InlineData("importe")]
    [InlineData("metodo")]
    public async Task UnPagoConfirmadoRechazaDatosDiferentes(string cambio)
    {
        var datos = await escenario.PrepararAsync();
        var factura = await EmitirAsync(datos);
        var original = await PagarAsync(factura, datos.Autor.Token);
        var body = new { metodo = cambio == "metodo" ? "Transferencia" : "Efectivo",
            monto = cambio == "importe" ? factura.Total + 1m : factura.Total,
            referencia = cambio == "metodo" ? "REF-NUEVA" : null };
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Post, Ruta(factura.Id), body, datos.Autor.Token));
        Assert.Equal(original.Id, await entorno.LeerAsync(db => db.Pagos.Where(p => p.FacturaId == factura.Id).Select(p => p.Id).SingleAsync()));
    }
}
