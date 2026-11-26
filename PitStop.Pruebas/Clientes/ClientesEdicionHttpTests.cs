using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Clientes;

public sealed class ClientesEdicionHttpTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Ruta = "/api/clientes/";

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    public async Task RolesAutorizados_EditanEInactivan_SinDuplicarBitacora(string rol)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        var actor = rol == "Administrador" ? admin : await ActorAsync(rol);
        var s = Editar(c);
        s.Nombre = "Nombre actualizado";
        s.Correo = "actualizado@pitstop.example";
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, actor.Token));
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, actor.Token));
        var actual = await DetalleAsync(c.Id, admin.Token);
        Assert.Equal((c.Id, s.Nombre, s.Correo, true), (actual.Id, actual.Nombre, actual.Correo, actual.Activo));
        Assert.Equal(1, await LogsAsync(c.Id, "Editar cliente"));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(c.Id, actor.Token));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(c.Id, actor.Token));
        Assert.Equal(1, await LogsAsync(c.Id, "Inactivar cliente"));
        Assert.False((await DetalleAsync(c.Id, admin.Token)).Activo);
        Assert.True(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Entidad == "Cliente" && b.EntidadId == c.Id
            && b.Accion == "Editar cliente" && b.UsuarioId == actor.Id)));
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task IdentidadSinPermiso_RechazaAmbasRutas(string? rol, int esperado)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        string? token = rol is null ? null : (await ActorAsync(rol)).Token;
        var s = Editar(c);
        s.Nombre = "Cambio rechazado";
        Assert.Equal((HttpStatusCode)esperado, await PutAsync(c.Id, s, token));
        Assert.Equal((HttpStatusCode)esperado, await BajaAsync(c.Id, token));
        Assert.Equal(c.Nombre, (await DetalleAsync(c.Id, admin.Token)).Nombre);
        Assert.Equal(0, await LogsAsync(c.Id, "Editar cliente"));
        Assert.Equal(0, await LogsAsync(c.Id, "Inactivar cliente"));
    }

    [Theory]
    [InlineData("identificacion")]
    [InlineData("nombre")]
    [InlineData("telefono")]
    [InlineData("correo")]
    [InlineData("usuarioId")]
    public async Task FormatoInvalido_Devuelve400YConservaLaFicha(string campo)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        var s = Editar(c);
        switch (campo)
        {
            case "identificacion": s.Identificacion = new string('X', 31); break;
            case "nombre": s.Nombre = " "; break;
            case "telefono": s.Telefono = "8888111"; break;
            case "correo": s.Correo = "invalido"; break;
            case "usuarioId": s.UsuarioId = 0; break;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(c.Id, s, admin.Token));
        Assert.Equal(c.Identificacion, (await DetalleAsync(c.Id, admin.Token)).Identificacion);
        Assert.Equal(0, await LogsAsync(c.Id, "Editar cliente"));
    }

    [Theory]
    [InlineData("activo", true)]
    [InlineData("id", 777)]
    [InlineData("autorId", 777)]
    public async Task PropiedadAjenaAlContrato_Devuelve400(string campo, object valor)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        var body = new Dictionary<string, object?>
        {
            ["identificacion"] = c.Identificacion, ["nombre"] = c.Nombre, ["telefono"] = c.Telefono,
            ["correo"] = c.Correo, ["direccion"] = c.Direccion, ["usuarioId"] = c.UsuarioId, [campo] = valor
        };
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(c.Id, body, admin.Token));
        Assert.Equal(0, await LogsAsync(c.Id, "Editar cliente"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClienteInexistente_Devuelve404(bool editar)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        var estado = editar ? await PutAsync(int.MaxValue, Editar(c), admin.Token) : await BajaAsync(int.MaxValue, admin.Token);
        Assert.Equal(HttpStatusCode.NotFound, estado);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task IdNoPositivo_Devuelve400(int id)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(id, Editar(c), admin.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await BajaAsync(id, admin.Token));
    }

    [Fact]
    public async Task IdentificacionDuplicada_Devuelve409YConservaLaAnterior()
    {
        var admin = await ActorAsync("Administrador");
        var a = await NuevoAsync(admin.Token);
        var b = await NuevoAsync(admin.Token);
        var s = Editar(a);
        s.Identificacion = b.Identificacion;
        Assert.Equal(HttpStatusCode.Conflict, await PutAsync(a.Id, s, admin.Token));
        Assert.Equal(a.Identificacion, (await DetalleAsync(a.Id, admin.Token)).Identificacion);
        Assert.Equal(0, await LogsAsync(a.Id, "Editar cliente"));
    }

    [Fact]
    public async Task CuentaDeOtroCliente_Devuelve409()
    {
        var admin = await ActorAsync("Administrador");
        var usuario = await CuentaAsync("Cliente");
        await NuevoAsync(admin.Token, usuario.Id);
        var c = await NuevoAsync(admin.Token);
        var s = Editar(c);
        s.UsuarioId = usuario.Id;
        Assert.Equal(HttpStatusCode.Conflict, await PutAsync(c.Id, s, admin.Token));
        Assert.Null((await DetalleAsync(c.Id, admin.Token)).UsuarioId);
    }

    [Theory]
    [InlineData("inexistente")]
    [InlineData("otro-rol")]
    [InlineData("inactiva")]
    public async Task NuevaCuentaInvalida_Devuelve400(string caso)
    {
        var admin = await ActorAsync("Administrador");
        int idUsuario = int.MaxValue;
        if (caso != "inexistente")
        {
            var u = await CuentaAsync(caso == "otro-rol" ? "Mecánico" : "Cliente");
            idUsuario = u.Id;
            if (caso == "inactiva") await BajaCuentaAsync(u.Id, admin.Token);
        }
        var c = await NuevoAsync(admin.Token);
        var s = Editar(c);
        s.UsuarioId = idUsuario;
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(c.Id, s, admin.Token));
        Assert.Null((await DetalleAsync(c.Id, admin.Token)).UsuarioId);
    }

    [Fact]
    public async Task CambiarVinculo_AplicaVisibilidadActualAUnTokenYaEmitido()
    {
        var admin = await ActorAsync("Administrador");
        var anterior = await CuentaAsync("Cliente");
        var nuevo = await CuentaAsync("Cliente");
        var c = await NuevoAsync(admin.Token, anterior.Id);
        string tokenAnterior = await e.TokenAsync(anterior.Correo, e.Clave);
        string tokenNuevo = await e.TokenAsync(nuevo.Correo, e.Clave);
        Assert.Equal(HttpStatusCode.OK, await EstadoGetAsync(c.Id, tokenAnterior));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoGetAsync(c.Id, tokenNuevo));
        var s = Editar(c);
        s.UsuarioId = nuevo.Id;
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, admin.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoGetAsync(c.Id, tokenAnterior));
        Assert.Equal(HttpStatusCode.OK, await EstadoGetAsync(c.Id, tokenNuevo));
    }

    [Fact]
    public async Task UsuarioIdNull_DesvinculaLaCuenta()
    {
        var admin = await ActorAsync("Administrador");
        var u = await CuentaAsync("Cliente");
        var c = await NuevoAsync(admin.Token, u.Id);
        var s = Editar(c);
        s.UsuarioId = null;
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, admin.Token));
        Assert.Null((await DetalleAsync(c.Id, admin.Token)).UsuarioId);
        Assert.True(await e.LeerAsync(db => db.Users.AnyAsync(x => x.Id == u.Id && x.Activo)));
    }

    [Fact]
    public async Task VinculoHistoricoConCuentaInactiva_SePuedeConservarAlEditarContacto()
    {
        var admin = await ActorAsync("Administrador");
        var u = await CuentaAsync("Cliente");
        var c = await NuevoAsync(admin.Token, u.Id);
        await BajaCuentaAsync(u.Id, admin.Token);
        var s = Editar(c);
        s.Telefono = "88882222";
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, admin.Token));
        Assert.Equal(u.Id, (await DetalleAsync(c.Id, admin.Token)).UsuarioId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FalloSqlEnBitacora_RevierteLaModificacion(bool editar)
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        string accion = editar ? "Editar cliente" : "Inactivar cliente";
        e.Fallo.Accion = accion;
        try
        {
            var s = Editar(c);
            s.Nombre = "Cambio que se revierte";
            Assert.Equal(HttpStatusCode.InternalServerError, editar ? await PutAsync(c.Id, s, admin.Token) : await BajaAsync(c.Id, admin.Token));
        }
        finally { e.Fallo.Accion = null; }
        Assert.True(e.Fallo.BitacoraVisible);
        var actual = await DetalleAsync(c.Id, admin.Token);
        Assert.Equal((c.Nombre, true), (actual.Nombre, actual.Activo));
        Assert.Equal(0, await LogsAsync(c.Id, accion));
    }

    [Fact]
    public async Task InactivacionesSimultaneas_ProducenUnaSolaBitacora()
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        var estados = await Task.WhenAll(BajaAsync(c.Id, admin.Token), BajaAsync(c.Id, admin.Token));
        Assert.All(estados, x => Assert.Equal(HttpStatusCode.NoContent, x));
        Assert.Equal(1, await LogsAsync(c.Id, "Inactivar cliente"));
    }

    [Fact]
    public async Task EditarEInactivar_ConservaVehiculoOrdenFacturaYDetalle()
    {
        var admin = await ActorAsync("Administrador");
        var u = await CuentaAsync("Cliente");
        var c = await NuevoAsync(admin.Token, u.Id);
        await SembrarHistorialAsync(c.Id, admin.Id);
        string antes = await HistorialAsync(c.Id);
        var s = Editar(c);
        s.Nombre = "Contacto corregido";
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, admin.Token));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(c.Id, admin.Token));
        Assert.Equal(antes, await HistorialAsync(c.Id));
        Assert.True(await e.LeerAsync(db => db.Users.AnyAsync(x => x.Id == u.Id && x.Activo)));
        Assert.Equal(u.Id, (await DetalleAsync(c.Id, admin.Token)).UsuarioId);
    }

    [Fact]
    public async Task EdicionesConcurrentes_ConMismaIdentificacion_ProducenUn200YUn409()
    {
        var admin = await ActorAsync("Administrador");
        var a = await NuevoAsync(admin.Token);
        var b = await NuevoAsync(admin.Token);
        var uno = Editar(a);
        var dos = Editar(b);
        uno.Identificacion = Guid.NewGuid().ToString("N")[..30];
        dos.Identificacion = uno.Identificacion;
        var estados = await Task.WhenAll(PutAsync(a.Id, uno, admin.Token), PutAsync(b.Id, dos, admin.Token));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, estados.OrderBy(x => (int)x).ToArray());
        Assert.Equal(1, await e.LeerAsync(db => db.Clientes.CountAsync(c => c.Identificacion == uno.Identificacion)));
    }

    [Fact]
    public async Task EditarFichaInactiva_ConservaSuEstadoInactivo()
    {
        var admin = await ActorAsync("Administrador");
        var c = await NuevoAsync(admin.Token);
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(c.Id, admin.Token));
        var s = Editar(c);
        s.Nombre = "Dato histórico corregido";
        Assert.Equal(HttpStatusCode.OK, await PutAsync(c.Id, s, admin.Token));
        Assert.False((await DetalleAsync(c.Id, admin.Token)).Activo);
    }

    private static EditarClienteSolicitud Editar(ClienteConsulta c) => new()
    {
        Identificacion = c.Identificacion, Nombre = c.Nombre, Telefono = c.Telefono, Correo = c.Correo,
        Direccion = c.Direccion, UsuarioId = c.UsuarioId
    };
    private Task<int> LogsAsync(int id, string accion) =>
        e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Cliente" && b.EntidadId == id && b.Accion == accion));
    private async Task<HttpStatusCode> PutAsync(int id, object s, string? token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Put, Ruta + id, s, token);
        return r.StatusCode;
    }
    private async Task<HttpStatusCode> BajaAsync(int id, string? token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Patch, Ruta + id + "/inactivar", null, token);
        return r.StatusCode;
    }
    private async Task<HttpStatusCode> EstadoGetAsync(int id, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + id, null, token);
        return r.StatusCode;
    }
    private async Task<ClienteConsulta> DetalleAsync(int id, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + id, null, token);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
    }
    private async Task<ClienteConsulta> NuevoAsync(string token, int? usuarioId = null)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/clientes", new
        {
            identificacion = Guid.NewGuid().ToString("N")[..30], nombre = "Prueba edición clientes",
            telefono = "88881111", correo = "edicion@pitstop.example", usuarioId
        }, token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
    }
    private async Task<(int Id, string Token)> ActorAsync(string rol)
    {
        await e.IniciarAsync();
        if (rol == "Administrador")
        {
            int id = await e.LeerAsync(db => db.Users.Where(x => x.Email == EntornoM1Sql.CorreoAdmin).Select(x => x.Id).SingleAsync());
            return (id, await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave));
        }
        var c = await CuentaAsync(rol);
        return (c.Id, await e.TokenAsync(c.Correo, e.Clave));
    }
    private async Task<UsuarioConsulta> CuentaAsync(string rol)
    {
        await e.IniciarAsync();
        string token = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new
        {
            nombre = "Cuenta cierre RF04", correo = Guid.NewGuid().ToString("N") + "@pitstop.example",
            rol, contrasena = e.Clave
        }, token);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
    }
    private async Task BajaCuentaAsync(int id, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Patch, "/api/usuarios/" + id + "/inactivar", null, token);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }
    private Task<int> SembrarHistorialAsync(int clienteId, int autorId) => e.LeerAsync(async db =>
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        string placa = "C" + clienteId;
        string orden = "OT-" + clienteId.ToString("D6");
        string factura = "PIT-" + clienteId.ToString("D6");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.Vehiculos(Placa,Marca,Modelo,Anio,Color,Combustible,KilometrajeActual,ClienteId,Activo)
              VALUES ({placa},'Toyota','Echo',2001,'Azul','Gasolina',1000,{clienteId},1);
            DECLARE @vehiculo int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesTrabajo(Numero,VehiculoId,ClienteId,CreadaPorId,Estado,KmIngreso,Motivo,FechaCreacion)
              VALUES ({orden},@vehiculo,{clienteId},{autorId},'Lista para entrega',1000,'Prueba',SYSUTCDATETIME());
            DECLARE @orden int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesDetalle(OrdenId,Tipo,Descripcion,Cantidad,PrecioUnitario) VALUES (@orden,'Repuesto','Filtro',1,100);
            INSERT dbo.Facturas(Numero,OrdenId,ClienteId,FechaEmision,Subtotal,PorcentajeIva,MontoIva,Total,Estado,EmitidaPorId)
              VALUES ({factura},@orden,{clienteId},SYSUTCDATETIME(),100,13,13,113,'Pendiente',{autorId});
            DECLARE @factura int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.FacturasDetalle(FacturaId,Descripcion,Cantidad,PrecioUnitario,TotalLinea) VALUES (@factura,'Filtro',1,100,100);
            """);
        await tx.CommitAsync();
        return 1;
    });
    private Task<string> HistorialAsync(int clienteId) => e.LeerAsync(async db => JsonSerializer.Serialize(new
    {
        Vehiculos = await db.Vehiculos.AsNoTracking().Where(v => v.ClienteId == clienteId).OrderBy(v => v.Id).ToArrayAsync(),
        Ordenes = await db.OrdenesTrabajo.AsNoTracking().Where(o => o.ClienteId == clienteId).OrderBy(o => o.Id).ToArrayAsync(),
        Facturas = await db.Facturas.AsNoTracking().Where(f => f.ClienteId == clienteId).OrderBy(f => f.Id).ToArrayAsync(),
        Lineas = await db.FacturasDetalle.AsNoTracking().Where(d => db.Facturas.Any(f => f.Id == d.FacturaId && f.ClienteId == clienteId))
            .OrderBy(d => d.Id).ToArrayAsync()
    }));
}
