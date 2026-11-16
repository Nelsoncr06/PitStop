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

// API real, JWT firmado, Identity y SQL Server en el catálogo temporal de EntornoM1Sql.
public sealed class ClientesAltaHttpTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Ruta = "/api/clientes";

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    public async Task RolAutorizado_Devuelve201_YAuditaLaIdentidadDelJwt(string rol)
    {
        var actor = await ActorAsync(rol);
        var s = Valida();
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, actor.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.True(r.Headers.CacheControl?.NoStore == true);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "activo", "correo", "direccion", "id", "identificacion", "nombre", "telefono", "usuarioId" },
            json.RootElement.EnumerateObject().Select(x => x.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        var c = json.RootElement.Deserialize<ClienteConsulta>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(c.Id > 0 && c.Activo);
        Assert.Null(c.UsuarioId);
        Assert.Equal(s.Identificacion, c.Identificacion);
        Assert.True(await e.LeerAsync(db => db.Clientes.AnyAsync(x => x.Id == c.Id)));
        var bitacora = await e.LeerAsync(db => db.Bitacoras.AsNoTracking()
            .SingleAsync(b => b.Entidad == "Cliente" && b.EntidadId == c.Id && b.Accion == "Crear cliente"));
        Assert.Equal(actor.Id, bitacora.UsuarioId);
    }

    [Fact]
    public async Task SinToken_Devuelve401SinCrearCliente()
    {
        await e.IniciarAsync();
        var s = Valida();
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(s, null));
        await SinRegistroAsync(s);
    }

    [Theory]
    [InlineData("Mecánico")]
    [InlineData("Cliente")]
    public async Task RolSinPermiso_Devuelve403SinCrearCliente(string rol)
    {
        var actor = await ActorAsync(rol);
        var s = Valida();
        Assert.Equal(HttpStatusCode.Forbidden, await EstadoAsync(s, actor.Token));
        await SinRegistroAsync(s);
    }

    [Theory]
    [InlineData("identificacion")]
    [InlineData("identificacion-larga")]
    [InlineData("nombre")]
    [InlineData("telefono")]
    [InlineData("correo")]
    [InlineData("usuarioId")]
    public async Task EntradaInvalida_Devuelve400SinCrearCliente(string defecto)
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        switch (defecto)
        {
            case "identificacion": s.Identificacion = " "; break;
            case "identificacion-larga": s.Identificacion = new string('A', 31); break;
            case "nombre": s.Nombre = " "; break;
            case "telefono": s.Telefono = "8888111"; break;
            case "correo": s.Correo = "correo-invalido"; break;
            case "usuarioId": s.UsuarioId = 0; break;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(s, actor.Token));
        await SinRegistroAsync(s);
    }

    [Fact]
    public async Task IdentificacionDuplicada_Devuelve409ConUnaSolaAltaYBitacora()
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        Assert.Equal(HttpStatusCode.Created, await EstadoAsync(s, actor.Token));
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, actor.Token);
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal("La identificación ya está registrada.", json.RootElement.GetProperty("title").GetString());
        int id = await e.LeerAsync(db => db.Clientes.Where(c => c.Identificacion == s.Identificacion).Select(c => c.Id).SingleAsync());
        Assert.Equal(1, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Cliente" && b.EntidadId == id)));
    }

    [Fact]
    public async Task CuentaInexistente_Devuelve400()
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        s.UsuarioId = int.MaxValue;
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(s, actor.Token));
        await SinRegistroAsync(s);
    }

    [Fact]
    public async Task CuentaYaVinculada_Devuelve409()
    {
        var actor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var a = Valida();
        a.UsuarioId = cuenta.Id;
        var b = Valida();
        b.UsuarioId = cuenta.Id;
        Assert.Equal(HttpStatusCode.Created, await EstadoAsync(a, actor.Token));
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(b, actor.Token));
        await SinRegistroAsync(b);
    }

    [Fact]
    public async Task FalloSqlDeBitacora_Devuelve500GenericoYRevierteLaCreacion()
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        e.Fallo.Accion = "Crear cliente";
        try
        {
            using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, actor.Token);
            Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
            using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            Assert.Equal("No se pudo registrar el cliente.", json.RootElement.GetProperty("title").GetString());
            Assert.False(json.RootElement.TryGetProperty("detail", out _));
        }
        finally { e.Fallo.Accion = null; }
        Assert.True(e.Fallo.BitacoraVisible);
        int idBitacora = e.Fallo.BitacoraId;
        await SinRegistroAsync(s);
        Assert.False(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == idBitacora)));
        Assert.Equal(HttpStatusCode.Created, await EstadoAsync(s, actor.Token));
    }

    [Theory]
    [InlineData("activo", false)]
    [InlineData("id", 999)]
    [InlineData("autorId", 999)]
    public async Task CamposControladosPorElServidor_SeRechazan(string campo, object valor)
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        var cuerpo = new Dictionary<string, object?>
        {
            ["identificacion"] = s.Identificacion, ["nombre"] = s.Nombre,
            ["telefono"] = s.Telefono, ["correo"] = s.Correo, [campo] = valor
        };
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(cuerpo, actor.Token));
        await SinRegistroAsync(s);
    }

    [Fact]
    public async Task AutorInactivado_TokenAnteriorDevuelve401()
    {
        var actor = await ActorAsync("Recepcionista");
        var admin = await ActorAsync("Administrador");
        using var baja = await e.EnviarAsync(HttpMethod.Patch, "/api/usuarios/" + actor.Id + "/inactivar", null, admin.Token);
        Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
        var s = Valida();
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(s, actor.Token));
        await SinRegistroAsync(s);
    }

    [Fact]
    public async Task DosPeticionesSimultaneas_Devuelven201Y409()
    {
        var actor = await ActorAsync("Administrador");
        var s = Valida();
        var estados = await Task.WhenAll(EstadoAsync(s, actor.Token), EstadoAsync(s, actor.Token));
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, estados.OrderBy(x => (int)x).ToArray());
        Assert.Equal(1, await e.LeerAsync(db => db.Clientes.CountAsync(c => c.Identificacion == s.Identificacion)));
    }

    [Fact]
    public async Task UsuarioClienteValido_Devuelve201ConElVinculoSolicitado()
    {
        var actor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var s = Valida();
        s.UsuarioId = cuenta.Id;
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, actor.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var c = (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
        Assert.Equal(cuenta.Id, c.UsuarioId);
        Assert.Equal(s.Correo, c.Correo);
    }

    private async Task<HttpStatusCode> EstadoAsync(object cuerpo, string? jwt)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, cuerpo, jwt);
        return r.StatusCode;
    }

    private async Task SinRegistroAsync(CrearClienteSolicitud s) =>
        Assert.False(await e.LeerAsync(db => db.Clientes.AnyAsync(c => c.Identificacion == s.Identificacion)));

    private async Task<(int Id, string Token)> ActorAsync(string rol)
    {
        await e.IniciarAsync();
        if (rol == "Administrador")
        {
            int id = await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync());
            return (id, await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave));
        }
        var cuenta = await CuentaAsync(rol);
        return (cuenta.Id, await e.TokenAsync(cuenta.Correo, e.Clave));
    }

    private async Task<UsuarioConsulta> CuentaAsync(string rol)
    {
        await e.IniciarAsync();
        string jwt = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new
        {
            nombre = "Prueba HTTP clientes", correo = Guid.NewGuid().ToString("N") + "@pitstop.example",
            rol, contrasena = e.Clave
        }, jwt);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
    }

    private static CrearClienteSolicitud Valida() => new()
    {
        Identificacion = Guid.NewGuid().ToString("N")[..30], Nombre = "Cliente prueba HTTP",
        Telefono = "88881111", Correo = "contacto.http@pitstop.example", Direccion = null
    };
}
