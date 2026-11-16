using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Catalogos;

public sealed class CatalogoInicialHttpTests
{
    private const string Ruta = "/api/obd/codigos";

    [Fact]
    public async Task InicializarDosVeces_NoDuplicaNiSobrescribeOReactivaUnCodigoExistente()
    {
        using var e = new EntornoM1Sql(); await e.IniciarAsync();
        string token = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var alta = await e.EnviarAsync(HttpMethod.Post, Ruta, new CodigoObdSolicitud
        {
            Codigo = "P0300", Descripcion = "Descripción personalizada", Sistema = "Motor",
            CausasProbables = "Dato personalizado", Gravedad = "Media"
        }, token);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var codigo = (await alta.Content.ReadFromJsonAsync<CodigoObdConsulta>())!;
        using var baja = await e.EnviarAsync(HttpMethod.Patch, Ruta + "/" + codigo.Id + "/inactivar", null, token);
        Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
        var primera = await InicializarAsync(e, token);
        var segunda = await InicializarAsync(e, token);
        Assert.Equal((7, 1), (primera.CodigosCreados, primera.CodigosExistentes));
        Assert.Equal((0, 8), (segunda.CodigosCreados, segunda.CodigosExistentes));
        var actual = await e.LeerAsync(db => db.CodigosOBD.AsNoTracking().SingleAsync(c => c.Id == codigo.Id));
        Assert.False(actual.Activo); Assert.Equal("Descripción personalizada", actual.Descripcion);
        Assert.Equal(8, await e.LeerAsync(db => db.CodigosOBD.CountAsync()));
        Assert.Equal(8, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "CodigoOBD" && b.Accion == "Crear código OBD")));
        using var lista = await e.EnviarAsync(HttpMethod.Get, Ruta + "?busqueda=P03", null, token);
        lista.EnsureSuccessStatusCode();
        var p = (await lista.Content.ReadFromJsonAsync<PaginaCatalogo<CodigoObdConsulta>>())!;
        Assert.Equal(4, p.TotalRegistros); Assert.All(p.Elementos, c => Assert.True(c.Activo));
    }

    [Fact]
    public async Task FalloTrasInsertarBitacora_RevierteTodoElCatalogoInicial()
    {
        using var e = new EntornoM1Sql(); await e.IniciarAsync();
        string token = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        e.Fallo.Accion = "Crear código OBD";
        try
        {
            using var r = await e.EnviarAsync(HttpMethod.Post, Ruta + "/inicializar", null, token);
            Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
            Assert.True(e.Fallo.BitacoraVisible);
            Assert.Equal(0, await e.LeerAsync(db => db.CodigosOBD.CountAsync()));
            Assert.Equal(0, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "CodigoOBD")));
        }
        finally { e.Fallo.Accion = null; }
        Assert.Equal(8, (await InicializarAsync(e, token)).CodigosCreados);
    }

    [Fact]
    public async Task InicializacionesSimultaneas_UnSoloCatalogoYOchoBitacoras()
    {
        using var e = new EntornoM1Sql(); await e.IniciarAsync();
        string token = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        var resultados = await Task.WhenAll(InicializarAsync(e, token), InicializarAsync(e, token));
        Assert.Equal(new[] { 0, 8 }, resultados.Select(r => r.CodigosCreados).OrderBy(x => x).ToArray());
        Assert.Equal(8, await e.LeerAsync(db => db.CodigosOBD.CountAsync()));
        Assert.Equal(8, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "CodigoOBD" && b.Accion == "Crear código OBD")));
    }

    private static async Task<ResultadoInicializacionObd> InicializarAsync(EntornoM1Sql e, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta + "/inicializar", null, token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<ResultadoInicializacionObd>())!;
    }
}
