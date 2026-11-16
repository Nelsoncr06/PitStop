using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.LogicaNegocio.Ordenes;
using PitStop.Pruebas.Administracion;
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;
namespace PitStop.Pruebas.Ordenes.M3;

public sealed class AtomicidadYConcurrenciaM3Tests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 s=new(e);
    [Theory]
    [InlineData("crear")]
    [InlineData("asignar")]
    [InlineData("estado")]
    [InlineData("diagnostico")]
    [InlineData("crearLinea")]
    [InlineData("editarLinea")]
    public async Task FalloSqlTrasAuditoria_RevierteCadaEscrituraYPermiteReintento(string operacion)
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");
        var o=operacion is "diagnostico" or "crearLinea" or "editarLinea"?await s.ConTrabajoAsync(d):await s.CrearAsync(d);
        int lineaId=0;
        if(operacion=="editarLinea")
        {
            Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token));
            lineaId=(await s.ObtenerAsync(o.Id,d.Autor.Token)).Detalles[0].Id;
        }
        var antes=System.Text.Json.JsonSerializer.Serialize(await s.ObtenerAsync(o.Id,d.Autor.Token));
        string accion=operacion switch
        {"crear"=>"Crear orden de trabajo","asignar"=>"Asignar mecánico","estado"=>"Cambiar estado de orden",
         "diagnostico"=>"Guardar diagnóstico","crearLinea"=>"Agregar línea de orden",_=>"Editar línea de orden"};
        // En alta se usa otro vehículo para no quedar bloqueado por la orden de preparación.
        var alta=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)};
        Task<HttpStatusCode> Ejecutar()=>operacion switch
        {
            "crear"=>s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(alta,2000),d.Autor.Token),
            "asignar"=>s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m.Id},d.Autor.Token),
            "estado"=>s.CambiarAsync(o.Id,"En diagnóstico",d.Autor.Token),
            "diagnostico"=>s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Cambio rechazado",codigosObdIds=Array.Empty<int>()},d.Autor.Token),
            "crearLinea"=>s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token),
            _=>s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/detalles/"+lineaId,Linea(cantidad:2m,precio:10m),d.Autor.Token)
        };
        e.Fallo.Accion=accion;
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError,await Ejecutar());Assert.True(e.Fallo.BitacoraVisible);
            Assert.False(await e.LeerAsync(db=>db.Bitacoras.AnyAsync(b=>b.Id==e.Fallo.BitacoraId)));
            Assert.Equal(antes,System.Text.Json.JsonSerializer.Serialize(await s.ObtenerAsync(o.Id,d.Autor.Token)));
            Assert.Equal(1000,await s.KmAsync(alta.Vehiculo.Id));
            if(operacion=="crear")Assert.False(await e.LeerAsync(db=>db.OrdenesTrabajo.AnyAsync(x=>x.VehiculoId==alta.Vehiculo.Id)));
        }
        finally{e.Fallo.Accion=null;}
        Assert.Equal(operacion=="crear"?HttpStatusCode.Created:HttpStatusCode.OK,await Ejecutar());
    }
    [Fact]
    public async Task DosAltasMismoVehiculo_UnaOrdenUnaAuditoria()
    {
        var d=await s.PrepararAsync();var b=Solicitud(d);
        var estados=await Task.WhenAll(s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token),s.EstadoAsync(HttpMethod.Post,Ruta,b,d.Autor.Token));
        Assert.Equal(1,estados.Count(x=>x==HttpStatusCode.Created));Assert.Equal(1,estados.Count(x=>x==HttpStatusCode.Conflict));
        int id=await e.LeerAsync(db=>db.OrdenesTrabajo.Where(o=>o.VehiculoId==d.Vehiculo.Id).Select(o=>o.Id).SingleAsync());
        Assert.Equal(1,await s.LogsAsync(id,"Crear orden de trabajo"));Assert.Equal(1100,await s.KmAsync(d.Vehiculo.Id));
    }
    [Fact]
    public async Task AltasDeVehiculosDistintos_NumerosConsecutivosUnicos()
    {
        var d=await s.PrepararAsync();var otro=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)};
        var ordenes=await Task.WhenAll(s.CrearAsync(d),s.CrearAsync(otro));
        var n=ordenes.Select(o=>long.Parse(o.Numero[3..],System.Globalization.CultureInfo.InvariantCulture)).OrderBy(x=>x).ToArray();
        Assert.Equal(n[0]+1,n[1]);
    }
    [Theory]
    [InlineData("asignar")]
    [InlineData("estado")]
    [InlineData("diagnostico")]
    public async Task RepeticionesConcurrentes_NoDuplicanAuditoria(string operacion)
    {
        var d=await s.PrepararAsync();var m=await s.ActorAsync("Mecánico");var o=operacion=="diagnostico"?await s.ConTrabajoAsync(d):await s.CrearAsync(d);
        Task<HttpStatusCode> Ejecutar()=>operacion switch
        {
            "asignar"=>s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=m.Id},d.Autor.Token),
            "estado"=>s.CambiarAsync(o.Id,"En diagnóstico",d.Autor.Token),
            _=>s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Diagnóstico concurrente",codigosObdIds=Array.Empty<int>()},d.Autor.Token)
        };
        Assert.All(await Task.WhenAll(Ejecutar(),Ejecutar()),x=>Assert.Equal(HttpStatusCode.OK,x));
        string accion=operacion=="asignar"?"Asignar mecánico":operacion=="estado"?"Cambiar estado de orden":"Guardar diagnóstico";
        Assert.Equal(1,await s.LogsAsync(o.Id,accion));
    }
    [Fact]
    public async Task AgregarLineaContraLista_NoDejaListaSinLineasNiEditaDespues()
    {
        var d=await s.PrepararAsync();var o=await s.ConTrabajoAsync(d);Assert.Equal(HttpStatusCode.OK,await s.CambiarAsync(o.Id,"En reparación",d.Autor.Token));
        var estados=await Task.WhenAll(s.EstadoAsync(HttpMethod.Post,Ruta+"/"+o.Id+"/detalles",Linea(),d.Autor.Token),s.CambiarAsync(o.Id,"Lista para entrega",d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,estados[0]);Assert.Contains(estados[1],new[]{HttpStatusCode.OK,HttpStatusCode.Conflict});
        var x=await s.ObtenerAsync(o.Id,d.Autor.Token);Assert.Single(x.Detalles);Assert.Equal(estados[1]==HttpStatusCode.OK?"Lista para entrega":"En reparación",x.Estado);
    }
    [Fact]
    public async Task ReasignarContraDiagnostico_RevocaPermisoAlConfirmar()
    {
        var d=await s.PrepararAsync();var viejo=await s.ActorAsync("Mecánico");var nuevo=await s.ActorAsync("Mecánico");var o=await s.ConTrabajoAsync(d,viejo.Id);
        var estados=await Task.WhenAll(s.EstadoAsync(HttpMethod.Patch,Ruta+"/"+o.Id+"/mecanico",new{mecanicoId=nuevo.Id},d.Autor.Token),
            s.EstadoAsync(HttpMethod.Put,Ruta+"/"+o.Id+"/diagnostico",new{observaciones="Anterior",codigosObdIds=Array.Empty<int>()},viejo.Token));
        Assert.Equal(HttpStatusCode.OK,estados[0]);Assert.Contains(estados[1],new[]{HttpStatusCode.OK,HttpStatusCode.NotFound});
        Assert.Equal(HttpStatusCode.NotFound,await s.EstadoAsync(HttpMethod.Get,Ruta+"/"+o.Id,null,viejo.Token));
        Assert.Equal(nuevo.Id,(await s.ObtenerAsync(o.Id,nuevo.Token)).MecanicoId);
    }
    [Fact]
    public async Task AltaContraTransferencia_RespetaClienteAlConfirmar()
    {
        var d=await s.PrepararAsync();var nuevo=await s.ClienteAsync(d.Autor.Token);
        var estados=await Task.WhenAll(s.EstadoAsync(HttpMethod.Post,Ruta,Solicitud(d),d.Autor.Token),
            s.EstadoAsync(HttpMethod.Patch,"/api/vehiculos/"+d.Vehiculo.Id+"/propietario",new{clienteId=nuevo.Id},d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK,estados[1]);Assert.Contains(estados[0],new[]{HttpStatusCode.Created,HttpStatusCode.BadRequest});
        if(estados[0]==HttpStatusCode.Created)Assert.Equal(d.Cliente.Id,await e.LeerAsync(db=>db.OrdenesTrabajo.Where(o=>o.VehiculoId==d.Vehiculo.Id).Select(o=>o.ClienteId).SingleAsync()));
        else Assert.False(await e.LeerAsync(db=>db.OrdenesTrabajo.AnyAsync(o=>o.VehiculoId==d.Vehiculo.Id)));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutorSeRevalidaEnRepositorio_AunqueSeOmitieraMiddleware(bool inactivar)
    {
        var d=await s.PrepararAsync("Recepcionista");var admin=await s.ActorAsync();
        if(inactivar)Assert.Equal(HttpStatusCode.NoContent,await s.EstadoAsync(HttpMethod.Patch,"/api/usuarios/"+d.Autor.Id+"/inactivar",null,admin.Token));
        else Assert.Equal(HttpStatusCode.OK,await s.EstadoAsync(HttpMethod.Put,"/api/usuarios/"+d.Autor.Id,new{nombre="Prueba M3",correo=d.Autor.Correo,rol="Cliente"},admin.Token));
        var error=await Assert.ThrowsAsync<ErrorOrdenes>(()=>e.LeerAsync(db=>new ServicioOrdenes(new OrdenesRepositorio(db,
            new UsuariosConsultaRepositorio(db),new ClientesConsultaRepositorio(db),new VehiculosRepositorio(db,TimeProvider.System),
            new CatalogosRepositorio(db,TimeProvider.System),TimeProvider.System)).CrearAsync(new CrearOrdenSolicitud
            {ClienteId=d.Cliente.Id,VehiculoId=d.Vehiculo.Id,KmIngreso=1100,Motivo="Prueba de autor"},d.Autor.Id)));
        Assert.Equal(MotivoErrorOrdenes.SinPermiso,error.Motivo);
    }
}
