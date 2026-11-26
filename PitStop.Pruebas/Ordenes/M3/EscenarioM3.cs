using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Entidades.DTOs.Vehiculos;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Ordenes.M3;

internal sealed class EscenarioM3(EntornoM1Sql e)
{
    internal const string Ruta = "/api/ordenes";
    internal sealed record Actor(int Id, string Token, string Correo);
    internal sealed record Datos(Actor Autor, ClienteConsulta Cliente, VehiculoConsulta Vehiculo);
    internal async Task<Actor> ActorAsync(string rol = "Administrador")
    {
        await e.IniciarAsync();
        string token = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        if (rol == "Administrador") return new(await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin)
            .Select(u => u.Id).SingleAsync()), token, EntornoM1Sql.CorreoAdmin);
        string correo = Guid.NewGuid().ToString("N") + "@pitstop.example";
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new { nombre = "Prueba M3", correo, rol, contrasena = e.Clave }, token);
        r.EnsureSuccessStatusCode();
        return new((await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!.Id, await e.TokenAsync(correo, e.Clave), correo);
    }
    internal async Task<ClienteConsulta> ClienteAsync(string token, int? usuarioId = null)
    {
        string clave = "M3" + Guid.NewGuid().ToString("N")[..24];
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/clientes", new
        { identificacion = clave, nombre = "Cliente " + clave, telefono = "88881111", correo = "m3@pitstop.example", usuarioId }, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
    }
    internal async Task<VehiculoConsulta> VehiculoAsync(int clienteId, string token, int km = 1000)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/vehiculos", new
        {
            placa = "M3" + Guid.NewGuid().ToString("N")[..14], marca = "Toyota", modelo = "Echo",
            anio = 2001, color = "Azul", combustible = "Gasolina", kilometrajeActual = km, clienteId
        }, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<VehiculoConsulta>())!;
    }
    internal async Task<Datos> PrepararAsync(string rol = "Administrador")
    {
        var a = await ActorAsync(rol); var c = await ClienteAsync(a.Token); return new(a, c, await VehiculoAsync(c.Id, a.Token));
    }
    internal static Dictionary<string, object?> Solicitud(Datos d, int km = 1100, int? mecanicoId = null) => new()
    {
        ["clienteId"] = d.Cliente.Id, ["vehiculoId"] = d.Vehiculo.Id, ["kmIngreso"] = km,
        ["motivo"] = "M3 integración", ["mecanicoId"] = mecanicoId
    };
    internal static GuardarLineaOrdenSolicitud Linea(string tipo = "Servicio", decimal cantidad = 1.5m, decimal precio = 0.67m, int? tipoServicioId = null) => new()
    { Tipo = tipo, Descripcion = "Línea M3", Cantidad = cantidad, PrecioUnitario = precio, TipoServicioId = tipoServicioId };
    internal async Task<HttpStatusCode> EstadoAsync(HttpMethod metodo, string ruta, object? body = null, string? token = null)
    { using var r = await e.EnviarAsync(metodo, ruta, body, token); return r.StatusCode; }
    internal async Task<OrdenConsulta> CrearAsync(Datos d, int km = 1100, int? mecanicoId = null)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, Solicitud(d, km, mecanicoId), d.Autor.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode); return (await r.Content.ReadFromJsonAsync<OrdenConsulta>())!;
    }
    internal async Task<OrdenConsulta> ObtenerAsync(int id, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + "/" + id, null, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<OrdenConsulta>())!;
    }
    internal Task<HttpStatusCode> CambiarAsync(int id, string estado, string token, string? motivo = null) =>
        EstadoAsync(HttpMethod.Patch, Ruta + "/" + id + "/estado", new { estado, motivoCancelacion = motivo }, token);
    internal async Task<OrdenConsulta> ConTrabajoAsync(Datos d, int? mecanicoId = null)
    {
        var o = await CrearAsync(d, 1100, mecanicoId);
        Assert.Equal(HttpStatusCode.OK, await CambiarAsync(o.Id, "En diagnóstico", d.Autor.Token));
        return await ObtenerAsync(o.Id, d.Autor.Token);
    }
    internal async Task<OrdenConsulta> ListaParaEntregaAsync(Datos d, int? mecanicoId = null)
    {
        var o = await ConTrabajoAsync(d, mecanicoId);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Post, Ruta + "/" + o.Id + "/detalles", Linea(), d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await CambiarAsync(o.Id, "En reparación", d.Autor.Token));
        Assert.Equal(HttpStatusCode.OK, await CambiarAsync(o.Id, "Lista para entrega", d.Autor.Token));
        return await ObtenerAsync(o.Id, d.Autor.Token);
    }
    internal Task<int> KmAsync(int id) => e.LeerAsync(db => db.Vehiculos.Where(v => v.Id == id).Select(v => v.KilometrajeActual).SingleAsync());
    internal Task<int> LogsAsync(int id, string accion) => e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "OrdenTrabajo" && b.EntidadId == id && b.Accion == accion));
    internal Task<int> FacturaAsync(int ordenId, int clienteId, int autorId, string estado, bool correoFallido = false) => e.LeerAsync(async db =>
    {
        string numero = "M3-" + Guid.NewGuid().ToString("N")[..16];
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.Facturas(Numero,OrdenId,ClienteId,FechaEmision,Subtotal,PorcentajeIva,MontoIva,Total,Estado,EmitidaPorId)
              VALUES ({numero},{ordenId},{clienteId},SYSUTCDATETIME(),1.01,0,0,1.01,{estado},{autorId});
            """);
        int facturaId = await db.Facturas.Where(f => f.Numero == numero).Select(f => f.Id).SingleAsync();
        if (estado == "Pagada") await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.Pagos(FacturaId,Metodo,Monto,FechaPago,RegistradoPorId) VALUES ({facturaId},'Efectivo',1.01,SYSUTCDATETIME(),{autorId});
            """);
        if (correoFallido) await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.EnviosCorreo(FacturaId,Destino,Estado,Intentos,DetalleError,CreadoEn)
              VALUES ({facturaId},'m3@pitstop.example','Fallido',1,'Fallo de prueba',SYSUTCDATETIME());
            """);
        return facturaId;
    });
}
