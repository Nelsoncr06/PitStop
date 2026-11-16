using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Mantenimiento;
using PitStop.Pruebas.Administracion;
using PitStop.Pruebas.Ordenes.M3;
using Xunit;

namespace PitStop.Pruebas.Mantenimiento.M6;

public sealed class AlertasM6Tests(EntornoM1Sql entorno) : IClassFixture<EntornoM1Sql>
{
    private readonly EscenarioM3 escenario = new(entorno);
    private sealed class Reloj(DateTime fecha) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(fecha, TimeSpan.Zero);
    }

    [Theory]
    [InlineData(501,16,null)]
    [InlineData(500,16,"Próximo")]
    [InlineData(400,16,"Próximo")]
    [InlineData(0,16,"Próximo")]
    [InlineData(-1,16,"Vencido")]
    [InlineData(501,15,"Próximo")]
    [InlineData(501,0,"Próximo")]
    [InlineData(501,-1,"Vencido")]
    [InlineData(-1,0,"Vencido")]
    [InlineData(0,-1,"Vencido")]
    public async Task AplicaAmbosCriteriosSinDuplicar(int kmRestantes,int diasRestantes,string? esperado)
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.CrearAsync(datos);
        var fecha = new DateTime(2030,1,31,0,0,0,DateTimeKind.Utc);
        var reloj = new Reloj(fecha.AddMonths(1).AddDays(-diasRestantes));
        string nombre = "M6 " + Guid.NewGuid().ToString("N");
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TiposServicio(Nombre,Categoria,PrecioBase,IntervaloKm,IntervaloMeses,Activo)
              VALUES ({nombre},'Preventivo',1,5000,1,1);
            DECLARE @tipo int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesDetalle(OrdenId,Tipo,TipoServicioId,Descripcion,Cantidad,PrecioUnitario)
              VALUES ({orden.Id},'Servicio',@tipo,'Servicio de prueba',1,1);
            UPDATE dbo.OrdenesTrabajo SET Estado='Entregada', FechaEntrega={fecha} WHERE Id={orden.Id};
            UPDATE dbo.Vehiculos SET KilometrajeActual={orden.KmIngreso+5000-kmRestantes} WHERE Id={datos.Vehiculo.Id};
            """));
        async Task Calcular()
        {
            await entorno.LeerAsync(async db => {
                await new AlertasRepositorio(db,reloj).CalcularDiarioAsync(CancellationToken.None);
                return true;
            });
        }
        await Task.WhenAll(Calcular(),Calcular());
        using var r = await entorno.EnviarAsync(HttpMethod.Get,"/api/alertas?vehiculoId="+datos.Vehiculo.Id,null,datos.Autor.Token);
        r.EnsureSuccessStatusCode();
        var filas = (await r.Content.ReadFromJsonAsync<AlertaConsulta[]>())!;
        if (esperado is null) Assert.Empty(filas);
        else
        {
            var a = Assert.Single(filas);
            Assert.Equal(esperado,a.Estado);
            Assert.Equal(orden.KmIngreso+5000,a.KmVencimiento);
            Assert.Equal(fecha.AddMonths(1),a.FechaVencimiento);
        }
    }

    [Fact]
    public async Task EntregaDelServicioCierraAlertaEnLaMismaOperacion()
    {
        var datos = await escenario.PrepararAsync();
        var orden = await escenario.ConTrabajoAsync(datos);
        string nombre = "M6 " + Guid.NewGuid().ToString("N");
        await entorno.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TiposServicio(Nombre,Categoria,PrecioBase,IntervaloKm,Activo) VALUES ({nombre},'Preventivo',1,5000,1);
            DECLARE @tipo int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.AlertasMantenimiento(VehiculoId,TipoServicioId,Estado,KmVencimiento,FechaCalculo)
              VALUES ({datos.Vehiculo.Id},@tipo,N'Próximo',1200,SYSUTCDATETIME());
            """));
        int tipo = await entorno.LeerAsync(db => db.TiposServicio.Where(t=>t.Nombre==nombre).Select(t=>t.Id).SingleAsync());
        string ruta = "/api/ordenes/"+orden.Id+"/detalles";
        Assert.Equal(HttpStatusCode.OK,await escenario.EstadoAsync(HttpMethod.Post,ruta,EscenarioM3.Linea(tipoServicioId:tipo),datos.Autor.Token));
        foreach(string estado in new[]{"En reparación","Lista para entrega"})
            Assert.Equal(HttpStatusCode.OK,await escenario.CambiarAsync(orden.Id,estado,datos.Autor.Token));
        await escenario.FacturaAsync(orden.Id,datos.Cliente.Id,datos.Autor.Id,"Pagada");
        Assert.Equal(HttpStatusCode.OK,await escenario.CambiarAsync(orden.Id,"Entregada",datos.Autor.Token));
        string consulta = "/api/alertas?estado=Cerrada&vehiculoId="+datos.Vehiculo.Id;
        using var r = await entorno.EnviarAsync(HttpMethod.Get,consulta,null,datos.Autor.Token);
        r.EnsureSuccessStatusCode();
        Assert.Equal(tipo,Assert.Single((await r.Content.ReadFromJsonAsync<AlertaConsulta[]>())!).TipoServicioId);
        var ajeno = await escenario.ActorAsync("Cliente");
        using var otra = await entorno.EnviarAsync(HttpMethod.Get,consulta,null,ajeno.Token);
        otra.EnsureSuccessStatusCode();
        Assert.Empty((await otra.Content.ReadFromJsonAsync<AlertaConsulta[]>())!);
    }
}
