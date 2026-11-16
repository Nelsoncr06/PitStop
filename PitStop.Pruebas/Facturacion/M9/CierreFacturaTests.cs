using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.LogicaNegocio.Facturacion;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.Facturacion.M9;

public sealed class CierreFacturaTests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private static readonly object Motivo = new { motivo = "Corrección solicitada por recepción" };
    private const string Ruta = "/api/facturas/";
    private sealed class Reloj(DateTimeOffset inicio) : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = inicio;
        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    private async Task<FacturaEmitida> Emitir(EscenarioM3.Datos datos)
    {
        var orden = await escenario.ListaParaEntregaAsync(datos);
        using var r = await entorno.EnviarAsync(HttpMethod.Post, $"/api/ordenes/{orden.Id}/factura", jwt: datos.Autor.Token);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<FacturaEmitida>())!;
    }

    private async Task<PagoRegistrado> Pagar(FacturaEmitida f, string token)
    {
        using var r = await entorno.EnviarAsync(HttpMethod.Post, Ruta + f.Id + "/pagos",
            new { metodo = "Efectivo", monto = f.Total }, token);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<PagoRegistrado>())!;
    }

    private Task<bool> Procesar(int id, TimeProvider reloj, Func<int,string,string,byte[],CancellationToken,Task> transporte) =>
        entorno.LeerAsync(async db =>
        {
            var repo = new FacturasRepositorio(db, new UsuariosConsultaRepositorio(db));
            await repo.ProcesarEnvioAsync(id, reloj, DocumentoFactura.Generar, transporte, default);
            return true;
        });

    [Fact]
    public async Task DosProcesadoresUnSoloEnvioYDescargaIdenticaAlAdjunto()
    {
        var datos = await escenario.PrepararAsync();
        var f = await Emitir(datos);
        var pago = await Pagar(f, datos.Autor.Token);
        byte[]? adjunto = null;
        int llamadas = 0;
        Task Transporte(int id, string numero, string destino, byte[] bytes, CancellationToken ct)
        {
            Interlocked.Increment(ref llamadas);
            adjunto = bytes;
            return Task.CompletedTask;
        }
        await Task.WhenAll(Procesar(pago.EnvioCorreoId!.Value, TimeProvider.System, Transporte),
            Procesar(pago.EnvioCorreoId.Value, TimeProvider.System, Transporte));
        Assert.Equal(1, llamadas);
        Assert.NotNull(adjunto);
        using var pdf = await entorno.EnviarAsync(HttpMethod.Get, Ruta + f.Id + "/pdf", jwt: datos.Autor.Token);
        pdf.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var descarga = await pdf.Content.ReadAsByteArrayAsync();
        Assert.True(descarga.AsSpan().StartsWith("%PDF-"u8));
        Assert.Equal(adjunto, descarga);
        Assert.Equal(1, await entorno.LeerAsync(db => db.IntentosEnvioCorreo.CountAsync(i =>
            i.EnvioCorreoId == pago.EnvioCorreoId && i.Exitoso)));
    }

    [Fact]
    public async Task FalloYReintentosCadaCincoMinutosConservanElPagoYPermitenReenvio()
    {
        var datos = await escenario.PrepararAsync();
        var f = await Emitir(datos);
        var pago = await Pagar(f, datos.Autor.Token);
        var reloj = new Reloj(DateTimeOffset.UtcNow);
        int envioId = pago.EnvioCorreoId!.Value;
        int llamadas = 0;
        Task Fallar(int id,string numero,string correo,byte[] doc,CancellationToken ct)
        {
            llamadas++;
            throw new InvalidOperationException("SMTP de prueba");
        }
        await Procesar(envioId, reloj, Fallar);
        for (int intento = 1; intento <= 3; intento++)
        {
            reloj.Ahora = reloj.Ahora.AddMinutes(5).AddSeconds(-1);
            await Procesar(envioId, reloj, Fallar);
            Assert.Equal(intento, llamadas);
            reloj.Ahora = reloj.Ahora.AddSeconds(1);
            await Procesar(envioId, reloj, Fallar);
        }
        reloj.Ahora = reloj.Ahora.AddHours(1);
        await Procesar(envioId, reloj, Fallar);
        Assert.Equal(4, llamadas);
        Assert.Equal(4, await entorno.LeerAsync(db => db.IntentosEnvioCorreo.CountAsync(i => i.EnvioCorreoId == envioId && !i.Exitoso)));
        using var reenvio = await entorno.EnviarAsync(HttpMethod.Post, Ruta + f.Id + "/reenviar",
            new { destino = "alterno@pitstop.example" }, datos.Autor.Token);
        Assert.Equal(HttpStatusCode.Accepted, reenvio.StatusCode);
        var nuevo = await entorno.LeerAsync(db => db.EnviosCorreo.SingleAsync(e => e.FacturaId == f.Id && e.Id != envioId));
        string? destinatario = null;
        await Procesar(nuevo.Id, reloj, (_,_,correo,_,_) => { destinatario = correo; return Task.CompletedTask; });
        Assert.Equal("alterno@pitstop.example", destinatario);
        Assert.Equal(1, await entorno.LeerAsync(db => db.Pagos.CountAsync(p => p.FacturaId == f.Id)));
        Assert.Equal("Pagada", await entorno.LeerAsync(db => db.Facturas.Where(x => x.Id == f.Id).Select(x => x.Estado).SingleAsync()));
    }

    [Fact]
    public async Task CadaClienteSoloConsultaSusFacturasYElMecanicoCareceDeAcceso()
    {
        var admin = await escenario.ActorAsync();
        var propio = await escenario.ActorAsync("Cliente");
        var ajeno = await escenario.ActorAsync("Cliente");
        var mecanico = await escenario.ActorAsync("Mecánico");
        var cliente = await escenario.ClienteAsync(admin.Token, propio.Id);
        var f = await Emitir(new EscenarioM3.Datos(admin,cliente,await escenario.VehiculoAsync(cliente.Id,admin.Token)));
        foreach (var sufijo in new[] { "", "/pdf" })
        {
            Assert.Equal(HttpStatusCode.OK, await escenario.EstadoAsync(HttpMethod.Get, Ruta + f.Id + sufijo, token: propio.Token));
            Assert.Equal(HttpStatusCode.NotFound, await escenario.EstadoAsync(HttpMethod.Get, Ruta + f.Id + sufijo, token: ajeno.Token));
            Assert.Equal(HttpStatusCode.Forbidden, await escenario.EstadoAsync(HttpMethod.Get, Ruta + f.Id + sufijo, token: mecanico.Token));
            Assert.Equal(HttpStatusCode.Unauthorized, await escenario.EstadoAsync(HttpMethod.Get, Ruta + f.Id + sufijo));
        }
        string url = Ruta + "?numero=" + f.Numero + "&clienteId=" + cliente.Id + "&estado=Pendiente";
        using var lista = await entorno.EnviarAsync(HttpMethod.Get,url,jwt:propio.Token);
        Assert.Equal(f.Id, Assert.Single((await lista.Content.ReadFromJsonAsync<PaginaFacturas>())!.Elementos).Id);
        using var vacia = await entorno.EnviarAsync(HttpMethod.Get,url,jwt:ajeno.Token);
        Assert.Empty((await vacia.Content.ReadFromJsonAsync<PaginaFacturas>())!.Elementos);
        Assert.Equal(HttpStatusCode.BadRequest,await escenario.EstadoAsync(HttpMethod.Get,
            Ruta + "?fechaDesde=2026-06-02&fechaHasta=2026-06-01",token:admin.Token));
    }

    [Fact]
    public async Task AnulacionOrdinariaExigePendienteAdministradorYMotivo()
    {
        var d = await escenario.PrepararAsync();
        var f = await Emitir(d);
        var recepcion = await escenario.ActorAsync("Recepcionista");
        string ruta = Ruta + f.Id + "/anular";
        Assert.Equal(HttpStatusCode.Forbidden, await escenario.EstadoAsync(HttpMethod.Patch,ruta,Motivo,recepcion.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await escenario.EstadoAsync(HttpMethod.Patch,ruta,new { motivo="breve" },d.Autor.Token));
        Assert.Equal(HttpStatusCode.NoContent, await escenario.EstadoAsync(HttpMethod.Patch,ruta,Motivo,d.Autor.Token));
        Assert.Equal(1, await entorno.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad=="Factura" && b.EntidadId==f.Id && b.Accion=="Anular factura")));
        using var siguiente = await entorno.EnviarAsync(HttpMethod.Post,$"/api/ordenes/{f.OrdenId}/factura",jwt:d.Autor.Token);
        Assert.Equal(HttpStatusCode.Created,siguiente.StatusCode);
        Assert.Equal("Pendiente",(await siguiente.Content.ReadFromJsonAsync<FacturaEmitida>())!.Estado);
    }

    [Fact]
    public async Task ReemisionConcurrenteReconoceUnPagoConservaImportesYPermiteEntregar()
    {
        var d = await escenario.PrepararAsync();
        var f = await Emitir(d);
        var p = await Pagar(f,d.Autor.Token);
        string origen = Ruta + f.Id;
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Patch,origen + "/anular",Motivo,d.Autor.Token));
        var recepcion = await escenario.ActorAsync("Recepcionista");
        Assert.Equal(HttpStatusCode.Forbidden, await escenario.EstadoAsync(HttpMethod.Post,origen + "/reemision",Motivo,recepcion.Token));
        async Task<DetalleFactura> Reemitir()
        {
            using var r = await entorno.EnviarAsync(HttpMethod.Post,origen + "/reemision",Motivo,d.Autor.Token);
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<DetalleFactura>())!;
        }
        var resultados = await Task.WhenAll(Reemitir(),Reemitir());
        var nueva = resultados[0];
        Assert.Equal(nueva.Factura.Id,resultados[1].Factura.Id);
        Assert.NotEqual(f.Numero,nueva.Factura.Numero);
        Assert.Equal("Pagada",nueva.Factura.Estado);
        Assert.Equal(f.Id,nueva.FacturaSustituidaId);
        Assert.Equal(p.Id,nueva.PagoReconocidoId);
        Assert.Equal(f.Total,nueva.Factura.Total);
        Assert.Equal(f.Lineas.ToArray(),nueva.Lineas.ToArray());
        Assert.Equal(1,await entorno.LeerAsync(db => db.Pagos.CountAsync(x => db.Facturas.Any(i => i.Id==x.FacturaId && i.OrdenId==f.OrdenId))));
        Assert.Equal(1,await entorno.LeerAsync(db => db.EnviosCorreo.CountAsync(e => e.FacturaId==nueva.Factura.Id)));
        Assert.Equal(HttpStatusCode.Conflict,await escenario.EstadoAsync(HttpMethod.Post,Ruta+nueva.Factura.Id+"/pagos",
            new { metodo="Efectivo",monto=f.Total },d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,await escenario.CambiarAsync(f.OrdenId,"Entregada",d.Autor.Token));
        Assert.Equal(HttpStatusCode.Conflict,await escenario.EstadoAsync(HttpMethod.Post,Ruta+nueva.Factura.Id+"/reemision",Motivo,d.Autor.Token));
    }

    [Fact]
    public async Task FalloAlReconocerPagoRevierteLaSustitucionCompleta()
    {
        var d = await escenario.PrepararAsync();
        var f = await Emitir(d);
        await Pagar(f,d.Autor.Token);
        entorno.Fallo.Accion = "Reconocer pago";
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError,await escenario.EstadoAsync(HttpMethod.Post,Ruta+f.Id+"/reemision",Motivo,d.Autor.Token));
        }
        finally { entorno.Fallo.Accion = null; }
        var original = await entorno.LeerAsync(db => db.Facturas.SingleAsync(x => x.OrdenId==f.OrdenId));
        Assert.Equal(f.Id,original.Id);
        Assert.Equal("Pagada",original.Estado);
        Assert.Equal(1,await entorno.LeerAsync(db => db.Pagos.CountAsync(x => x.FacturaId==f.Id)));
    }

    [Fact]
    public async Task UnaSegundaSustitucionConservaElPrimerPagoYDescartaElEnvioObsoleto()
    {
        var d = await escenario.PrepararAsync();
        var f = await Emitir(d);
        var p = await Pagar(f, d.Autor.Token);
        async Task<DetalleFactura> Reemitir(int id)
        {
            using var r = await entorno.EnviarAsync(HttpMethod.Post, Ruta + id + "/reemision", Motivo, d.Autor.Token);
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<DetalleFactura>())!;
        }
        var primera = await Reemitir(f.Id);
        var segunda = await Reemitir(primera.Factura.Id);
        Assert.Equal(primera.Factura.Id, segunda.FacturaSustituidaId);
        Assert.Equal(p.Id, segunda.PagoReconocidoId);
        int correos = 0;
        await Procesar(p.EnvioCorreoId!.Value, TimeProvider.System, (_,_,_,_,_) => { correos++; return Task.CompletedTask; });
        Assert.Equal(0, correos);
        Assert.Equal(1, await entorno.LeerAsync(db => db.Facturas.CountAsync(x => x.OrdenId == f.OrdenId && x.Estado == "Pagada")));
        Assert.Equal(2, await entorno.LeerAsync(db => db.Facturas.CountAsync(x => x.OrdenId == f.OrdenId && x.Estado == "Anulada")));
    }

    [Fact]
    public async Task HistoricaEnviadaSinOriginalDevuelveConflictoYNoInventaElAdjunto()
    {
        var d = await escenario.PrepararAsync();
        var f = await Emitir(d);
        var p = await Pagar(f,d.Autor.Token);
        await entorno.LeerAsync(db => db.EnviosCorreo.Where(e => e.Id == p.EnvioCorreoId)
            .ExecuteUpdateAsync(x => x.SetProperty(e => e.Estado, "Enviado")));
        Assert.Equal(HttpStatusCode.Conflict, await escenario.EstadoAsync(HttpMethod.Get,Ruta + f.Id + "/pdf",token:d.Autor.Token));
        Assert.Null(await entorno.LeerAsync(db => db.Facturas.Where(x => x.Id == f.Id).Select(x => x.PdfOriginal).SingleAsync()));
    }
}
