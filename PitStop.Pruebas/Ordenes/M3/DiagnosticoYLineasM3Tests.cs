using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.Pruebas.Administracion;
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;
namespace PitStop.Pruebas.Ordenes.M3;

public sealed class DiagnosticoYLineasM3Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s=new(e);
    private static int _codigo=8100;
    private async Task<int> CodigoAsync(string token)
    {
        string codigo="U"+Interlocked.Increment(ref _codigo).ToString("D4");
        using var r=await e.EnviarAsync(HttpMethod.Post,"/api/obd/codigos",new
        {codigo,descripcion="Código M3",sistema="Sistema de prueba",causasProbables="Causas de prueba",gravedad="Media"},token);
        r.EnsureSuccessStatusCode();return (await r.Content.ReadFromJsonAsync<CodigoObdConsulta>())!.Id;
    }
    private async Task<int> TipoAsync(string token)
    {
        using var r=await e.EnviarAsync(HttpMethod.Post,"/api/tipos-servicio",new
        {nombre="Tipo M3 "+Guid.NewGuid().ToString("N"),categoria="Correctivo",precioBase=10m},token);
        r.EnsureSuccessStatusCode();return (await r.Content.ReadFromJsonAsync<TipoServicioConsulta>())!.Id;
    }
    [Fact]
    public async Task Diagnostico_AgregaSinDuplicarYConservaVinculosInactivos()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);int codigo=await CodigoAsync(d.Autor.Token);
        var b=new{observaciones="  Motor revisado  ",codigosObdIds=new[]{codigo}};
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",b,d.Autor.Token));
        Assert.Equal(1,await s.LogsAsync(o.Id,"Guardar diagnóstico"));
        Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,"/api/obd/codigos/"+codigo+"/inactivar",null,d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Revisión corregida",codigosObdIds=new[]{codigo}},d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Revisión corregida",codigosObdIds=Array.Empty<int>()},d.Autor.Token));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal("Revisión corregida",x.ObservacionesDiagnostico);
        Assert.Equal(codigo,Assert.Single(x.CodigosObd).Id);Assert.False(x.CodigosObd[0].Activo);Assert.Equal(2,await s.LogsAsync(o.Id,"Guardar diagnóstico"));
    }
    [Theory]
    [InlineData("inexistente")]
    [InlineData("inactivo")]
    [InlineData("duplicado")]
    [InlineData("cero")]
    [InlineData("nulo")]
    public async Task NuevosCodigosInvalidos_NoGuardanObservacionNiVinculos(string caso)
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);int codigo=await CodigoAsync(d.Autor.Token);
        if(caso=="inactivo")Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,"/api/obd/codigos/"+codigo+"/inactivar",null,d.Autor.Token));
        int[]? ids=caso=="nulo"?null:caso=="inexistente"?new[]{int.MaxValue}:caso=="cero"?new[]{0}:caso=="duplicado"?new[]{codigo,codigo}:new[]{codigo};
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="No debe guardarse",codigosObdIds=ids},d.Autor.Token));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Null(x.ObservacionesDiagnostico);Assert.Empty(x.CodigosObd);Assert.Equal(0,await s.LogsAsync(o.Id,"Guardar diagnóstico"));
    }
    [Theory]
    [InlineData("Recepcionista",403)]
    [InlineData("Cliente",403)]
    [InlineData("Mecánico",404)]
    public async Task OtroActorNoModificaDiagnosticoNiLineas(string rol,int codigo)
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);var a=await s.ActorAsync(rol);
        Assert.Equal((HttpStatusCode)codigo,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="No autorizado",codigosObdIds=Array.Empty<int>()},a.Token));
        Assert.Equal((HttpStatusCode)codigo,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),a.Token));
        Assert.Empty((await s.ObtenerAsync(o.Id,d.Autor.Token)).Detalles);
    }
    [Fact]
    public async Task MecanicoAsignado_DiagnosticaYEditaLineasConSubtotalDecimal()
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");var o=await s.ConTrabajoAsync(d,m.Id);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Diagnóstico técnico",codigosObdIds=Array.Empty<int>()},m.Token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),m.Token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea("Repuesto"),m.Token));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal(2.02m,x.Subtotal);Assert.All(x.Detalles,l=>Assert.Equal(1.01m,l.TotalLinea));
        int linea=x.Detalles[0].Id;
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/detalles/"+linea,Linea(cantidad:2m,precio:10m),m.Token));
        x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal(21.01m,x.Subtotal);Assert.Equal(1,await s.LogsAsync(o.Id,"Editar línea de orden"));
        Assert.Equal(2,await s.LogsAsync(o.Id,"Agregar línea de orden"));
    }
    [Theory]
    [InlineData("tipo")]
    [InlineData("descripcion")]
    [InlineData("cantidadCero")]
    [InlineData("cantidadNegativa")]
    [InlineData("cantidadPrecision")]
    [InlineData("cantidadGrande")]
    [InlineData("precioNegativo")]
    [InlineData("precioPrecision")]
    [InlineData("precioGrande")]
    [InlineData("cantidadAusente")]
    [InlineData("precioAusente")]
    [InlineData("repuestoConTipo")]
    [InlineData("campoAjeno")]
    public async Task LineaInvalida_NoAgregaNiEdita(string caso)
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token));
        int id=(await s.ObtenerAsync(o.Id,d.Autor.Token)).Detalles[0].Id;
        var b=new System.Collections.Generic.Dictionary<string,object?>
        { ["tipo"]="Servicio",["descripcion"]="Línea válida",["cantidad"]=1m,["precioUnitario"]=10m };
        switch(caso)
        {
            case "tipo":b["tipo"]="Otro";break;
            case "descripcion":b["descripcion"]="  ";break;
            case "cantidadCero":b["cantidad"]=0;break;
            case "cantidadNegativa":b["cantidad"]=-1;break;
            case "cantidadPrecision":b["cantidad"]=1.001m;break;
            case "cantidadGrande":b["cantidad"]=10000000000m;break;
            case "precioNegativo":b["precioUnitario"]=-1;break;
            case "precioPrecision":b["precioUnitario"]=1.001m;break;
            case "precioGrande":b["precioUnitario"]=10000000000m;break;
            case "cantidadAusente":b.Remove("cantidad");break;
            case "precioAusente":b.Remove("precioUnitario");break;
            case "repuestoConTipo":b["tipo"]="Repuesto";b["tipoServicioId"]=1;break;
            default:b["totalLinea"]=1;break;
        }
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",b,d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/detalles/"+id,b,d.Autor.Token));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal(1.01m,x.Subtotal);Assert.Single(x.Detalles);Assert.Equal(0,await s.LogsAsync(o.Id,"Editar línea de orden"));
    }
    [Fact]
    public async Task PrecioCeroYCantidadFraccionaria_SonValidos()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(cantidad:0.01m,precio:0m),d.Autor.Token));
        Assert.Equal(0m,(await s.ObtenerAsync(o.Id,d.Autor.Token)).Subtotal);
    }
    [Fact]
    public async Task TipoServicioInactivo_NoAsociaNuevoPeroConservaPrecioYVinculoPrevios()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);int tipo=await TipoAsync(d.Autor.Token);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(tipoServicioId:tipo),d.Autor.Token));
        int linea=(await s.ObtenerAsync(o.Id,d.Autor.Token)).Detalles[0].Id;
        Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,"/api/tipos-servicio/"+tipo+"/inactivar",null,d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(tipoServicioId:tipo),d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/detalles/"+linea,Linea(cantidad:2m,tipoServicioId:tipo),d.Autor.Token));
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Equal(0.67m,x.Detalles[0].PrecioUnitario);Assert.Equal(tipo,x.Detalles[0].TipoServicioId);Assert.Equal(1.34m,x.Subtotal);
    }
    [Fact]
    public async Task LineaAjenaOInexistente_404SinModificarOtraOrden()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);var otro=await s.ConTrabajoAsync(await s.PrepararAsync());
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+otro.Id+"/detalles",Linea(),d.Autor.Token));
        int linea=(await s.ObtenerAsync(otro.Id,d.Autor.Token)).Detalles[0].Id;
        foreach(int id in new[]{linea,int.MaxValue})Assert.Equal(HttpStatusCode.NotFound,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/detalles/"+id,Linea(),d.Autor.Token));
        Assert.Equal(1.01m,(await s.ObtenerAsync(otro.Id,d.Autor.Token)).Subtotal);
    }
    [Theory]
    [InlineData("Recibida")]
    [InlineData("Lista para entrega")]
    [InlineData("Cancelada")]
    [InlineData("Entregada")]
    public async Task FueraDeEstadosTecnicos_NoSeEscribe(string estado)
    {
        var d=await s.PrepararAsync();var o=await s.CrearAsync(d);
        // Fixture de estados existentes; la transición real se verifica en FlujoEstadosM3Tests.
        await e.LeerAsync(db=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET Estado={estado} WHERE Id={o.Id}"));
        Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="No guardar",codigosObdIds=Array.Empty<int>()},d.Autor.Token));
        Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token));
    }
}
