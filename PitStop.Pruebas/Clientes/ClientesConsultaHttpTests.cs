using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Clientes;

public sealed class ClientesConsultaHttpTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Ruta = "/api/clientes";

    [Theory]
    [InlineData("Administrador", false)]
    [InlineData("Administrador", true)]
    [InlineData("Recepcionista", false)]
    [InlineData("Recepcionista", true)]
    public async Task RolesDelTaller_ConsultanListaYDetalle(string rol, bool detalle)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token, Marca());
        var actor = rol == "Administrador" ? admin : await ActorAsync(rol);
        using var r = await e.EnviarAsync(HttpMethod.Get, detalle ? Ruta + "/" + c.Id : Ruta, null, actor.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True(r.Headers.CacheControl?.NoStore == true);
        if (detalle)
        {
            var recibido = (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
            Assert.Equal((c.Id, c.Identificacion, c.Nombre, c.Correo), (recibido.Id, recibido.Identificacion, recibido.Nombre, recibido.Correo));
        }
        else
            Assert.True((await r.Content.ReadFromJsonAsync<PaginaClientes>())!.TotalRegistros > 0);
    }

    [Theory]
    [InlineData("/api/clientes")]
    [InlineData("/api/clientes/1")]
    public async Task SinToken_Devuelve401(string ruta)
    {
        await e.IniciarAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(ruta, null));
    }

    [Fact]
    public async Task IdentificadorInexistente_Devuelve404()
    {
        var admin = await ActorAsync("Administrador");
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(Ruta + "/2147483647", admin.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task IdentificadorNoPositivo_Devuelve400(int id)
    {
        var admin = await ActorAsync("Administrador");
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(Ruta + "/" + id, admin.Token));
    }

    [Theory]
    [InlineData("?pagina=0")]
    [InlineData("?pagina=x")]
    [InlineData("?tamanoPagina=0")]
    [InlineData("?tamanoPagina=101")]
    [InlineData("?activo=invalido")]
    public async Task ParametroInvalido_Devuelve400(string parametros)
    {
        var admin = await ActorAsync("Administrador");
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(Ruta + parametros, admin.Token));
    }

    [Fact]
    public async Task Paginacion_OrdenaPorIdYDevuelveTotalYUltimaPagina()
    {
        var admin = await ActorAsync("Administrador");
        string marca = Marca();
        var ids = new List<int>();
        for (int i = 0; i < 5; i++) ids.Add((await NuevoAsync(admin.Token, marca)).Id);
        string filtro = Buscar(marca) + "&tamanoPagina=2";
        var p1 = await PaginaAsync(filtro + "&pagina=1", admin.Token);
        var p2 = await PaginaAsync(filtro + "&pagina=2", admin.Token);
        var p3 = await PaginaAsync(filtro + "&pagina=3", admin.Token);
        Assert.Equal((1, 2, 5, 3), (p1.Pagina, p1.TamanoPagina, p1.TotalRegistros, p1.TotalPaginas));
        Assert.Equal(ids, p1.Elementos.Concat(p2.Elementos).Concat(p3.Elementos).Select(c => c.Id).ToList());
        Assert.Single(p3.Elementos);
    }

    [Theory]
    [InlineData("nombre")]
    [InlineData("identificacion")]
    [InlineData("placa")]
    public async Task BusquedaParcial_LocalizaPorLosTresCriterios(string criterio)
    {
        var admin = await ActorAsync("Administrador");
        string marca = Marca(), placa = Marca();
        var c = await NuevoAsync(admin.Token, marca);
        await VehiculoAsync(c.Id, placa, null, admin.Id);
        string buscar = criterio switch
        {
            "nombre" => marca, "identificacion" => c.Identificacion[..18], _ => placa[..10]
        };
        var pagina = await PaginaAsync(Buscar("  " + buscar + "  "), admin.Token);
        Assert.Equal(c.Id, Assert.Single(pagina.Elementos).Id);
    }

    [Fact]
    public async Task ActivoOpcional_ConservaAccesoALosRegistrosInactivos()
    {
        var admin = await ActorAsync("Administrador");
        string marca = Marca();
        var activo = await NuevoAsync(admin.Token, marca);
        var inactivo = await NuevoAsync(admin.Token, marca);
        await e.LeerAsync(db => db.Clientes.Where(c => c.Id == inactivo.Id).ExecuteUpdateAsync(u => u.SetProperty(c => c.Activo, false)));
        var todos = await PaginaAsync(Buscar(marca), admin.Token);
        var activos = await PaginaAsync(Buscar(marca) + "&activo=true", admin.Token);
        var inactivos = await PaginaAsync(Buscar(marca) + "&activo=false", admin.Token);
        Assert.Equal(2, todos.TotalRegistros);
        Assert.Equal(activo.Id, Assert.Single(activos.Elementos).Id);
        Assert.Equal(inactivo.Id, Assert.Single(inactivos.Elementos).Id);
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + "/" + inactivo.Id, null, admin.Token);
        r.EnsureSuccessStatusCode();
        Assert.False((await r.Content.ReadFromJsonAsync<ClienteConsulta>())!.Activo);
    }

    [Fact]
    public async Task SinResultadosOPaginaPosterior_Devuelve200ConElementosVacios()
    {
        var admin = await ActorAsync("Administrador");
        var vacia = await PaginaAsync(Buscar(Marca()), admin.Token);
        Assert.Empty(vacia.Elementos);
        Assert.Equal((0, 0), (vacia.TotalRegistros, vacia.TotalPaginas));
        string marca = Marca();
        await NuevoAsync(admin.Token, marca);
        var posterior = await PaginaAsync(Buscar(marca) + "&pagina=2&tamanoPagina=1", admin.Token);
        Assert.Empty(posterior.Elementos);
        Assert.Equal((1, 1), (posterior.TotalRegistros, posterior.TotalPaginas));
    }

    [Fact]
    public async Task PaginaMuyAlta_DevuelveListaVaciaSinDesbordamiento()
    {
        var admin = await ActorAsync("Administrador");
        var pagina = await PaginaAsync("?pagina=2147483647&tamanoPagina=100", admin.Token);
        Assert.Empty(pagina.Elementos);
    }

    [Fact]
    public async Task PorcentajeEnBusqueda_SeTrataComoTextoLiteral()
    {
        var admin = await ActorAsync("Administrador");
        string marca = Marca();
        var c = await NuevoAsync(admin.Token, marca + "%especial");
        await NuevoAsync(admin.Token, marca + "normal");
        var pagina = await PaginaAsync(Buscar(marca + "%"), admin.Token);
        Assert.Equal(c.Id, Assert.Single(pagina.Elementos).Id);
    }

    [Fact]
    public async Task Leer_NoAgregaBitacoraNiRenuevaActividad()
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token, Marca());
        int antes = await e.LeerAsync(db => db.Bitacoras.CountAsync());
        var sesiones = await e.LeerAsync(db => db.SesionesUsuario.AsNoTracking().Where(s => s.UsuarioId == admin.Id).OrderBy(s => s.Id).ToArrayAsync());
        await PaginaAsync("", admin.Token);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(Ruta + "/" + c.Id, admin.Token));
        Assert.Equal(antes, await e.LeerAsync(db => db.Bitacoras.CountAsync()));
        var despues = await e.LeerAsync(db => db.SesionesUsuario.AsNoTracking().Where(s => s.UsuarioId == admin.Id).OrderBy(s => s.Id).ToArrayAsync());
        Assert.Equal(sesiones.Select(s => (s.Id, s.UltimaActividadUtc)), despues.Select(s => (s.Id, s.UltimaActividadUtc)));
    }

    [Fact]
    public async Task Cliente_ConsultaSoloSuFicha_YOcultaIdsYBusquedasAjenas()
    {
        var admin = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var propio = await NuevoAsync(admin.Token, Marca(), cuenta.Id);
        var ajeno = await NuevoAsync(admin.Token, Marca());
        string jwt = await e.TokenAsync(cuenta.Correo, e.Clave);
        var pagina = await PaginaAsync("", jwt);
        Assert.Equal(1, pagina.TotalRegistros);
        Assert.Equal(propio.Id, Assert.Single(pagina.Elementos).Id);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(Ruta + "/" + propio.Id, jwt));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(Ruta + "/" + ajeno.Id, jwt));
        Assert.Empty((await PaginaAsync(Buscar(ajeno.Identificacion), jwt)).Elementos);
    }

    [Fact]
    public async Task Mecanico_VeClientesAsignados_YBusquedaPorPlacaRespetaElVehiculoAsignado()
    {
        var admin = await ActorAsync("Administrador");
        var mecanico = await ActorAsync("Mecánico");
        var otro = await ActorAsync("Mecánico");
        var asignado = await NuevoAsync(admin.Token, Marca());
        var ajeno = await NuevoAsync(admin.Token, Marca());
        string placaPropia = Marca(), placaAjena = Marca(), segundaAjena = Marca();
        await VehiculoAsync(asignado.Id, placaPropia, mecanico.Id, admin.Id);
        await VehiculoAsync(ajeno.Id, placaAjena, otro.Id, admin.Id);
        await VehiculoAsync(asignado.Id, segundaAjena, otro.Id, admin.Id);
        var pagina = await PaginaAsync("", mecanico.Token);
        Assert.Equal(asignado.Id, Assert.Single(pagina.Elementos).Id);
        Assert.Equal(1, pagina.TotalRegistros);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(Ruta + "/" + asignado.Id, mecanico.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(Ruta + "/" + ajeno.Id, mecanico.Token));
        Assert.Equal(asignado.Id, Assert.Single((await PaginaAsync(Buscar(placaPropia), mecanico.Token)).Elementos).Id);
        Assert.Empty((await PaginaAsync(Buscar(placaAjena), mecanico.Token)).Elementos);
        Assert.Empty((await PaginaAsync(Buscar(segundaAjena), mecanico.Token)).Elementos);
    }

    [Fact]
    public async Task ClienteSinVinculo_ObtieneListaVacia()
    {
        var admin = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var c = await NuevoAsync(admin.Token, Marca());
        string jwt = await e.TokenAsync(cuenta.Correo, e.Clave);
        var pagina = await PaginaAsync("", jwt);
        Assert.Empty(pagina.Elementos);
        Assert.Equal(0, pagina.TotalRegistros);
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(Ruta + "/" + c.Id, jwt));
    }

    private static string Marca() => "Q" + Guid.NewGuid().ToString("N")[..14];
    private static string Buscar(string texto) => "?buscar=" + Uri.EscapeDataString(texto);

    private async Task<PaginaClientes> PaginaAsync(string parametros, string jwt)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + parametros, null, jwt);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<PaginaClientes>())!;
    }

    private async Task<HttpStatusCode> EstadoAsync(string ruta, string? jwt)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, ruta, null, jwt);
        return r.StatusCode;
    }

    private async Task<ClienteConsulta> NuevoAsync(string jwt, string nombre, int? usuarioId = null)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, new
        {
            identificacion = Guid.NewGuid().ToString("N")[..30], nombre, telefono = "88881111",
            correo = "consulta@pitstop.example", usuarioId
        }, jwt);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
    }

    private async Task<(int Id, string Token)> ActorAsync(string rol)
    {
        await e.IniciarAsync();
        if (rol == "Administrador")
        {
            int id = await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync());
            return (id, await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave));
        }
        var c = await CuentaAsync(rol);
        return (c.Id, await e.TokenAsync(c.Correo, e.Clave));
    }

    private async Task<UsuarioConsulta> CuentaAsync(string rol)
    {
        await e.IniciarAsync();
        string jwt = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new
        {
            nombre = "Prueba consulta clientes", correo = Guid.NewGuid().ToString("N") + "@pitstop.example",
            rol, contrasena = e.Clave
        }, jwt);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
    }

    private Task<int> VehiculoAsync(int clienteId, string placa, int? mecanicoId, int autorId) =>
        e.LeerAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.Vehiculos(Placa, Marca, Modelo, Anio, Color, Combustible, KilometrajeActual, ClienteId, Activo)
                VALUES ({placa}, 'Toyota', 'Echo', 2001, 'Azul', 'Gasolina', 1000, {clienteId}, 1);
                DECLARE @vehiculo int = CONVERT(int,SCOPE_IDENTITY());
                IF {mecanicoId} IS NOT NULL
                BEGIN
                    INSERT dbo.OrdenesTrabajo(Numero, VehiculoId, ClienteId, MecanicoId, CreadaPorId,
                                             Estado, KmIngreso, Motivo, FechaCreacion)
                    VALUES ('OT-' + RIGHT('000000' + CONVERT(varchar(10), @vehiculo), 6), @vehiculo, {clienteId},
                            {mecanicoId}, {autorId}, 'Recibida', 1000, 'Prueba de visibilidad', SYSUTCDATETIME());
                END;
                """);
            await tx.CommitAsync();
            return 1;
        });
}
