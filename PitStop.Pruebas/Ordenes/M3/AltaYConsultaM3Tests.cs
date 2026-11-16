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
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;
namespace PitStop.Pruebas.Ordenes.M3;

public sealed class AltaYConsultaM3Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s = new(e);
    [Theory]
    [InlineData("Administrador", 1000)]
    [InlineData("Recepcionista", 1500)]
    public async Task Alta_AutorUtcLocationKmYBitacora(string rol, int km)
    {
        var d=await s.PrepararAsync(rol);var m=await s.ActorAsync("Mecánico");var body=Solicitud(d,km,m.Id);body["motivo"]="  Revisión  ";
        DateTime desde=DateTime.UtcNow;
        using var r=await e.EnviarAsync(HttpMethod.Post,Ruta,body,d.Autor.Token);Assert.Equal(HttpStatusCode.Created,r.StatusCode);
        var o=(await r.Content.ReadFromJsonAsync<OrdenConsulta>())!;
        Assert.Equal("Recibida",o.Estado);Assert.Equal("Revisión",o.Motivo);Assert.Matches("^OT-[0-9]{6,17}$",o.Numero);
        Assert.Equal(d.Autor.Id,o.CreadaPorId);Assert.Equal(m.Id,o.MecanicoId);Assert.Equal(d.Cliente.Id,o.ClienteId);
        Assert.Equal(d.Vehiculo.Placa,o.Placa);Assert.Equal(d.Cliente.Nombre,o.ClienteNombre);Assert.Equal("Prueba M3",o.MecanicoNombre);
        Assert.Equal(DateTimeKind.Utc,o.FechaCreacion.Kind);Assert.InRange(o.FechaCreacion,desde.AddSeconds(-1),DateTime.UtcNow.AddSeconds(1));
        Assert.Null(o.FechaEntrega);Assert.Empty(o.Detalles);Assert.Empty(o.CodigosObd);Assert.Equal(0m,o.Subtotal);
        Assert.NotNull(r.Headers.Location);Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Get,r.Headers.Location!.ToString(),null,d.Autor.Token));
        Assert.Equal(km,await s.KmAsync(d.Vehiculo.Id));Assert.Equal(1,await s.LogsAsync(o.Id,"Crear orden de trabajo"));
    }
    [Theory]
    [InlineData("clienteId")]
    [InlineData("vehiculoId")]
    [InlineData("kmIngreso")]
    [InlineData("motivo")]
    public async Task CamposAusentes_NoCreanOrden(string campo)
    {
        var d=await s.PrepararAsync();var b=Solicitud(d);b.Remove(campo);
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token));
        Assert.Equal(1000,await s.KmAsync(d.Vehiculo.Id));Assert.False(await e.LeerAsync(db=>db.OrdenesTrabajo.AnyAsync(o=>o.VehiculoId==d.Vehiculo.Id)));
    }
    [Theory]
    [InlineData("clienteId")]
    [InlineData("vehiculoId")]
    [InlineData("mecanicoId")]
    [InlineData("propietario")]
    [InlineData("rol")]
    public async Task ReferenciasInvalidas_NoEscriben(string caso)
    {
        var d=await s.PrepararAsync();var b=Solicitud(d);
        if(caso=="propietario")b["clienteId"]=(await s.ClienteAsync(d.Autor.Token)).Id;
        else if(caso=="rol")b["mecanicoId"]=d.Autor.Id;
        else b[caso]=int.MaxValue;
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token));
        Assert.Equal(1000,await s.KmAsync(d.Vehiculo.Id));
    }
    [Theory]
    [InlineData("cliente")]
    [InlineData("vehiculo")]
    [InlineData("mecanico")]
    public async Task ReferenciasInactivas_SeRevalidan(string caso)
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");
        string ruta=caso=="cliente"?"/api/clientes/"+d.Cliente.Id:caso=="vehiculo"?"/api/vehiculos/"+d.Vehiculo.Id:"/api/usuarios/"+m.Id;
        Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,ruta+"/inactivar",null,d.Autor.Token));
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(d,1100,m.Id),d.Autor.Token));
    }
    [Theory]
    [InlineData("kmNegativo")]
    [InlineData("kmFraccionario")]
    [InlineData("kmExcedeInt")]
    [InlineData("idCero")]
    [InlineData("motivoVacio")]
    [InlineData("motivoLargo")]
    public async Task FormatosInvalidos_Devuelven400(string caso)
    {
        var d=await s.PrepararAsync();var b=Solicitud(d);
        switch(caso)
        {
            case "kmNegativo": b["kmIngreso"]=-1;break;
            case "kmFraccionario":b["kmIngreso"]=1000.5m;break;
            case "kmExcedeInt":b["kmIngreso"]=2147483648L;break;
            case "idCero":b["vehiculoId"]=0;break;
            case "motivoVacio":b["motivo"]=" \t ";break;
            default:b["motivo"]=new string('x',501);break;
        }
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token));
    }
    [Theory]
    [InlineData("numero")]
    [InlineData("estado")]
    [InlineData("creadaPorId")]
    [InlineData("subtotal")]
    public async Task PropiedadesDelServidor_SeRechazan(string campo)
    {
        var d=await s.PrepararAsync();var b=Solicitud(d);b[campo]="dato externo";
        Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token));
    }
    [Fact]
    public async Task KmCeroYMotivo500_SinMecanicoSonValidos()
    {
        var d=await s.PrepararAsync();d=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token,0)};
        var b=Solicitud(d,0);b.Remove("mecanicoId");b["motivo"]=new string('x',500);
        using var r=await e.EnviarAsync(HttpMethod.Post,Ruta,b,d.Autor.Token);Assert.Equal(HttpStatusCode.Created,r.StatusCode);
        var o=(await r.Content.ReadFromJsonAsync<OrdenConsulta>())!;Assert.Null(o.MecanicoId);Assert.Equal(0,o.KmIngreso);
    }
    [Fact]
    public async Task KmMenorYOrdenAbierta_ConflictoSinNuevaAuditoria()
    {
        var d=await s.PrepararAsync();Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(d,999),d.Autor.Token));
        var o=await s.CrearAsync(d);Assert.Equal(HttpStatusCode.Conflict,await s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(d,2000),d.Autor.Token));
        Assert.Equal(1100,await s.KmAsync(d.Vehiculo.Id));Assert.Equal(1,await s.LogsAsync(o.Id,"Crear orden de trabajo"));
    }
    [Theory]
    [InlineData(null,401)]
    [InlineData("Cliente",403)]
    [InlineData("Mecánico",403)]
    public async Task CrearSinPermiso_Rechaza(string? rol,int codigo)
    {
        var d=await s.PrepararAsync();string? token=rol is null?null:(await s.ActorAsync(rol)).Token;
        Assert.Equal((HttpStatusCode)codigo,await s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(d),token));
    }
    [Fact]
    public async Task Transferencia_NoCedeOrdenesDelAnteriorYRespetaAsignacion()
    {
        var d=await s.PrepararAsync();var viejo=await s.ActorAsync("Cliente");var nuevo=await s.ActorAsync("Cliente");
        var m=await s.ActorAsync("Mecánico");var otro=await s.ActorAsync("Mecánico");
        var c=await s.ClienteAsync(d.Autor.Token,viejo.Id);var n=await s.ClienteAsync(d.Autor.Token,nuevo.Id);
        d=d with{Cliente=c,Vehiculo=await s.VehiculoAsync(c.Id,d.Autor.Token)};var o=await s.CrearAsync(d,1100,m.Id);
        Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Patch,"/api/vehiculos/"+d.Vehiculo.Id+"/propietario",new{clienteId=n.Id},d.Autor.Token));
        foreach(string token in new[]{viejo.Token,m.Token,d.Autor.Token,(await s.ActorAsync("Recepcionista")).Token})Assert.Equal(c.Id,(await s.ObtenerAsync(o.Id,token)).ClienteId);
        foreach(string token in new[]{nuevo.Token,otro.Token})Assert.Equal(HttpStatusCode.NotFound,await s.EstadoAsync(HttpMethod.Get,Ruta+"/"+o.Id,null,token));
        using var r=await e.EnviarAsync(HttpMethod.Get,Ruta+"?clienteId="+c.Id+"&mecanicoId="+m.Id,null,nuevo.Token);
        r.EnsureSuccessStatusCode();Assert.Empty((await r.Content.ReadFromJsonAsync<PaginaOrdenes>())!.Elementos);
    }
    [Fact]
    public async Task FiltrosPaginacionYDetalle_NoMutanYNoPublicanColeccionesEnLista()
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");var o=await s.CrearAsync(d,1100,m.Id);
        DateTime fecha=new(2030,2,1,23,59,59,DateTimeKind.Utc);
        await e.LeerAsync(db=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET FechaCreacion={fecha} WHERE Id={o.Id}"));
        string filtro="?clienteId="+d.Cliente.Id+"&mecanicoId="+m.Id+"&estado=Recibida&placa="+d.Vehiculo.Placa[2..].ToLowerInvariant()+"&fechaDesde=2030-02-01&fechaHasta=2030-02-01";
        using var r=await e.EnviarAsync(HttpMethod.Get,Ruta+filtro,null,d.Autor.Token);r.EnsureSuccessStatusCode();
        var json=await r.Content.ReadFromJsonAsync<JsonElement>();Assert.Equal(1,json.GetProperty("totalRegistros").GetInt32());
        var fila=json.GetProperty("elementos")[0];Assert.Equal(o.Id,fila.GetProperty("id").GetInt32());Assert.False(fila.TryGetProperty("detalles",out _));Assert.False(fila.TryGetProperty("subtotal",out _));
        using var vacia=await e.EnviarAsync(HttpMethod.Get,Ruta+filtro+"&pagina=2147483647&tamanoPagina=100",null,d.Autor.Token);
        vacia.EnsureSuccessStatusCode();var p=(await vacia.Content.ReadFromJsonAsync<PaginaOrdenes>())!;Assert.Empty(p.Elementos);Assert.Equal(1,p.TotalRegistros);
        Assert.Equal(1,await s.LogsAsync(o.Id,"Crear orden de trabajo"));Assert.Equal(1100,await s.KmAsync(d.Vehiculo.Id));
    }
    [Theory]
    [InlineData("estado=Otro")]
    [InlineData("pagina=0")]
    [InlineData("tamanoPagina=101")]
    [InlineData("fechaDesde=2030-02-02&fechaHasta=2030-02-01")]
    [InlineData("fechaHasta=invalida")]
    [InlineData("clienteId=0")]
    [InlineData("mecanicoId=-1")]
    public async Task ConsultaInvalida_Devuelve400(string filtro)
    {var a=await s.ActorAsync();Assert.Equal(HttpStatusCode.BadRequest,await s.EstadoAsync(HttpMethod.Get,Ruta+"?"+filtro,null,a.Token));}
    [Theory]
    [InlineData(0,400)]
    [InlineData(-1,400)]
    [InlineData(2147483647,404)]
    public async Task DetalleIdInvalido(int id,int codigo)
    {var a=await s.ActorAsync();Assert.Equal((HttpStatusCode)codigo,await s.EstadoAsync(HttpMethod.Get,Ruta+"/"+id,null,a.Token));}
    [Fact]
    public async Task ConsultaSinToken_Devuelve401()
    {Assert.Equal(HttpStatusCode.Unauthorized,await s.EstadoAsync(HttpMethod.Get,Ruta));}
}
