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

public sealed class FlujoEstadosM3Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s=new(e);
    [Fact]
    public async Task Reasignacion_CambiaAmbitoYSoloAuditaCambios()
    {
        var d=await s.PrepararAsync();var m1=await s.ActorAsync("Mecánico");var m2=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d,1100,m1.Id);
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m2.Id},d.Autor.Token));
        Assert.Equal(1,await s.LogsAsync(o.Id,"Asignar mecánico"));Assert.Equal(m2.Id,(await s.ObtenerAsync(o.Id,d.Autor.Token)).MecanicoId);
        Assert.Equal(HttpStatusCode.NotFound,await s.EstadoAsync(HttpMethod.Get,Ruta+"/"+o.Id,null,m1.Token));
        Assert.Equal(HttpStatusCode.NotFound,await s.CambiarAsync(o.Id,"En diagnóstico",m1.Token));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En diagnóstico",m2.Token));
    }
    [Theory]
    [InlineData("Recepcionista")]
    [InlineData("Administrador")]
    public async Task AsignaDesdeRecepcionOAdministracion(string rol)
    {
        var d=await s.PrepararAsync(rol);var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m.Id},d.Autor.Token));
    }
    [Theory]
    [InlineData("Cliente")]
    [InlineData("Mecánico")]
    public async Task NoPuedeAsignarPorRol(string rol)
    {
        var d=await s.PrepararAsync();var a=await s.ActorAsync(rol);var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d);
        Assert.Equal(HttpStatusCode.Forbidden,await s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m.Id},a.Token));
        Assert.Null((await s.ObtenerAsync(o.Id,d.Autor.Token)).MecanicoId);
    }
    [Theory]
    [InlineData("inactivo")]
    [InlineData("otroRol")]
    [InlineData("inexistente")]
    [InlineData("nulo")]
    public async Task AsignacionInvalida_NoCambia(string caso)
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d);
        if(caso=="inactivo")Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,"/api/usuarios/"+m.Id+"/inactivar",null,d.Autor.Token));
        int? id=caso=="otroRol"?d.Autor.Id:caso=="inexistente"?int.MaxValue:caso=="nulo"?null:m.Id;
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=id},d.Autor.Token));
        Assert.Equal(0,await s.LogsAsync(o.Id,"Asignar mecánico"));
    }
    [Theory]
    [InlineData("Administrador")]
    [InlineData("Mecánico")]
    public async Task FlujoTecnicoCompleto_HastaListaConLinea(string rol)
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d,1100,m.Id);string token=rol=="Administrador"?d.Autor.Token:m.Token;
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En diagnóstico",token));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En diagnóstico",token));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En reparación",token));
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"Lista para entrega",token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),token));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"Lista para entrega",token));
        Assert.Equal("Lista para entrega",(await s.ObtenerAsync(o.Id,d.Autor.Token)).Estado);
        Assert.Equal(3,await s.LogsAsync(o.Id,"Cambiar estado de orden"));
    }
    [Theory]
    [InlineData("En reparación")]
    [InlineData("Lista para entrega")]
    [InlineData("Entregada")]
    public async Task NoSaltaDesdeRecibida(string siguiente)
    {
        var d=await s.PrepararAsync();var o=await s.CrearAsync(d);
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,siguiente,d.Autor.Token));
        Assert.Equal("Recibida",(await s.ObtenerAsync(o.Id,d.Autor.Token)).Estado);Assert.Equal(0,await s.LogsAsync(o.Id,"Cambiar estado de orden"));
    }
    [Fact]
    public async Task NoRetrocedeNiPermiteEstadosInventados()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"Recibida",d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest,await s.CambiarAsync(o.Id,"Otro",d.Autor.Token));
        Assert.Equal("En diagnóstico",(await s.ObtenerAsync(o.Id,d.Autor.Token)).Estado);
    }
    [Fact]
    public async Task RecepcionNoAvanzaTecnicoYMecanicoNoCancelaNiEntrega()
    {
        var d=await s.PrepararAsync();var r=await s.ActorAsync("Recepcionista");var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d,1100,m.Id);
        Assert.Equal(HttpStatusCode.Forbidden,await s.CambiarAsync(o.Id,"En diagnóstico",r.Token));
        Assert.Equal(HttpStatusCode.Forbidden,await s.CambiarAsync(o.Id,"Cancelada",m.Token,"No autorizado"));
        Assert.Equal(HttpStatusCode.Forbidden,await s.CambiarAsync(o.Id,"Entregada",m.Token));
    }
    [Theory]
    [InlineData("Recibida")]
    [InlineData("En diagnóstico")]
    [InlineData("En reparación")]
    public async Task CancelaSoloAntesDeLista_ConservaNumeroLiberaVehiculo(string origen)
    {
        var d=await s.PrepararAsync();var r=await s.ActorAsync("Recepcionista");var o=await s.CrearAsync(d);
        if(origen!="Recibida")Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En diagnóstico",d.Autor.Token));
        if(origen=="En reparación")Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En reparación",d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"Cancelada",r.Token,"  Cliente no continúa  "));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal("Cliente no continúa",x.MotivoCancelacion);Assert.Null(x.FechaEntrega);Assert.Equal(o.Numero,x.Numero);
        int logs=await s.LogsAsync(o.Id,"Cambiar estado de orden");
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"Cancelada",r.Token,"Cliente no continúa"));Assert.Equal(logs,await s.LogsAsync(o.Id,"Cambiar estado de orden"));
        var nueva=await s.CrearAsync(d,1200);Assert.NotEqual(o.Numero,nueva.Numero);Assert.Equal("Recibida",nueva.Estado);
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"En diagnóstico",d.Autor.Token));
    }
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CancelacionSinMotivo_400(string? motivo)
    {
        var d=await s.PrepararAsync();var o=await s.CrearAsync(d);Assert.Equal(HttpStatusCode.BadRequest,await s.CambiarAsync(o.Id,"Cancelada",d.Autor.Token,motivo));
        Assert.Equal("Recibida",(await s.ObtenerAsync(o.Id,d.Autor.Token)).Estado);
    }
    [Fact]
    public async Task DesdeListaNoCancelaNiEntregaSinFactura()
    {
        var d=await s.PrepararAsync();var o=await s.ListaParaEntregaAsync(d);
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"Cancelada",d.Autor.Token,"No procede"));
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"Entregada",d.Autor.Token));
        Assert.Null((await s.ObtenerAsync(o.Id,d.Autor.Token)).FechaEntrega);
    }
    [Theory]
    [InlineData("Pendiente")]
    [InlineData("Anulada")]
    public async Task FacturaNoPagada_NoPermiteEntregar(string estado)
    {
        var d=await s.PrepararAsync();var o=await s.ListaParaEntregaAsync(d);await s.FacturaAsync(o.Id,d.Cliente.Id,d.Autor.Id,estado);
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"Entregada",d.Autor.Token));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FacturaPagada_EntregaAunqueCorreoFalleYNoDuplicaFecha(bool correoFallido)
    {
        var d=await s.PrepararAsync();var o=await s.ListaParaEntregaAsync(d);int factura=await s.FacturaAsync(o.Id,d.Cliente.Id,d.Autor.Id,"Pagada",correoFallido);
        var r=await s.ActorAsync("Recepcionista");DateTime desde=DateTime.UtcNow;
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"Entregada",r.Token));var x=await s.ObtenerAsync(o.Id,d.Autor.Token);
        Assert.NotNull(x.FechaEntrega);Assert.Equal(DateTimeKind.Utc,x.FechaEntrega!.Value.Kind);Assert.InRange(x.FechaEntrega.Value,desde.AddSeconds(-1),DateTime.UtcNow.AddSeconds(1));
        Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"Entregada",r.Token));Assert.Equal(x.FechaEntrega,(await s.ObtenerAsync(o.Id,d.Autor.Token)).FechaEntrega);
        Assert.Equal(4,await s.LogsAsync(o.Id,"Cambiar estado de orden"));
        Assert.Equal("Pagada",await e.LeerAsync(db=>db.Facturas.Where(f=>f.Id==factura).Select(f=>f.Estado).SingleAsync()));
        if(correoFallido)Assert.True(await e.LeerAsync(db=>db.EnviosCorreo.AnyAsync(c=>c.FacturaId==factura&&c.Estado=="Fallido")));
    }
    [Theory]
    [InlineData("Pendiente")]
    [InlineData("Anulada")]
    [InlineData("Pagada")]
    public async Task FacturaEmitida_BloqueaContenidoAsignacionYEstadosTecnicos(string estado)
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);var m=await s.ActorAsync("Mecánico");await s.FacturaAsync(o.Id,d.Cliente.Id,d.Autor.Id,estado);
        Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m.Id},d.Autor.Token));
        Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token));
        Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="No guardar",codigosObdIds=Array.Empty<int>()},d.Autor.Token));
        Assert.Equal(HttpStatusCode.Conflict,await s.CambiarAsync(o.Id,"En reparación",d.Autor.Token));
    }
}
