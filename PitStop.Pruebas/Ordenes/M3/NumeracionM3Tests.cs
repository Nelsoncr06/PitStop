using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Pruebas.Administracion;
using Xunit;
using static PitStop.Pruebas.Ordenes.M3.EscenarioM3;
namespace PitStop.Pruebas.Ordenes.M3;

public sealed class NumeracionM3Tests
{
    [Theory]
    [InlineData("OT-999999","OT-1000000")]
    [InlineData("Legado-0007","OT-000001")]
    public async Task MaximoNumericoYLegados_ConservaHistorico(string anterior,string esperado)
    {
        using var e=new EntornoM1Sql();var s=new EscenarioM3(e);var d=await s.PrepararAsync();var uno=await s.CrearAsync(d);
        await e.LeerAsync(db=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET Numero={anterior} WHERE Id={uno.Id}"));
        var otro=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)};
        Assert.Equal(esperado,(await s.CrearAsync(otro)).Numero);Assert.Equal(anterior,(await s.ObtenerAsync(uno.Id,d.Autor.Token)).Numero);
    }
    [Fact]
    public async Task MezclaSeisYSieteDigitos_NoUsaMaximoLexicografico()
    {
        using var e=new EntornoM1Sql();var s=new EscenarioM3(e);var d=await s.PrepararAsync();var uno=await s.CrearAsync(d);
        var dos=await s.CrearAsync(d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)});
        await e.LeerAsync(async db=>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET Numero='OT-999999' WHERE Id={uno.Id}");
            return await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET Numero='OT-1000000' WHERE Id={dos.Id}");
        });
        var tercero=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)};Assert.Equal("OT-1000001",(await s.CrearAsync(tercero)).Numero);
    }
    [Fact]
    public async Task NumeroAgotado_NoTruncaNiModificaVehiculo()
    {
        using var e=new EntornoM1Sql();var s=new EscenarioM3(e);var d=await s.PrepararAsync();var o=await s.CrearAsync(d);
        await e.LeerAsync(db=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.OrdenesTrabajo SET Numero='OT-99999999999999999' WHERE Id={o.Id}"));
        var otro=d with{Vehiculo=await s.VehiculoAsync(d.Cliente.Id,d.Autor.Token)};
        Assert.Equal(System.Net.HttpStatusCode.Conflict,await s.EstadoAsync(System.Net.Http.HttpMethod.Post,Ruta,Solicitud(otro,2000),d.Autor.Token));
        Assert.Equal(1000,await s.KmAsync(otro.Vehiculo.Id));
    }
    [Fact]
    public async Task RollbackDeAlta_NoConsumeNumeroDeNegocio()
    {
        using var e=new EntornoM1Sql();var s=new EscenarioM3(e);var d=await s.PrepararAsync();e.Fallo.Accion="Crear orden de trabajo";
        try{Assert.Equal(System.Net.HttpStatusCode.InternalServerError,await s.EstadoAsync(System.Net.Http.HttpMethod.Post,Ruta,Solicitud(d),d.Autor.Token));}
        finally{e.Fallo.Accion=null;}
        Assert.Equal("OT-000001",(await s.CrearAsync(d)).Numero);
    }
}
