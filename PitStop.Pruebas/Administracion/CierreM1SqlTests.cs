using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using Xunit;

namespace PitStop.Pruebas.Administracion;

public sealed class CierreM1SqlTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Usuarios = "/api/usuarios", Config = "/api/configuracion", Sesion = "/api/auth/sesion";

    [Fact]
    public async Task Alta_FalloRealAntesDelCommit_RevierteUsuarioRolYBitacora_PermiteReintento()
    {
        string admin = await AdminAsync(), correo = CorreoNuevo();
        var alta = DatosAlta(correo, "Recepcionista");
        e.Fallo.Accion = "Crear usuario";
        try
        {
            using var fallo = await e.EnviarAsync(HttpMethod.Post, Usuarios, alta, admin);
            Assert.Equal(HttpStatusCode.InternalServerError, fallo.StatusCode);
            Assert.DoesNotContain("51079", await fallo.Content.ReadAsStringAsync());
        }
        finally { e.Fallo.Accion = null; }

        Assert.True(e.Fallo.BitacoraVisible && e.Fallo.UsuarioYRolVisibles);
        int id = e.Fallo.EntidadId, bitacora = e.Fallo.BitacoraId;
        Assert.True(id > 0 && bitacora > 0);
        Assert.False(await e.LeerAsync(db => db.Users.AnyAsync(u => u.Id == id || u.Email == correo)));
        Assert.False(await e.LeerAsync(db => db.UserRoles.AnyAsync(v => v.UserId == id)));
        Assert.False(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == bitacora)));
        var nuevo = await CrearAsync(admin, "Recepcionista", correo);
        Assert.Equal(1, await NumeroBitacorasAsync(nuevo.Id, "Crear usuario"));
    }

    [Fact]
    public async Task AltasSimultaneas_MismoCorreo_ProducenUn201Un409YUnSoloRol()
    {
        string admin = await AdminAsync(), correo = CorreoNuevo();
        var alta = DatosAlta(correo, "Cliente");
        var resultados = await Task.WhenAll(EstadoAsync(HttpMethod.Post, Usuarios, alta, admin),
            EstadoAsync(HttpMethod.Post, Usuarios, alta, admin));
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, resultados.OrderBy(c => (int)c).ToArray());
        var id = await e.LeerAsync(db => db.Users.Where(u => u.Email == correo).Select(u => u.Id).SingleAsync());
        Assert.Equal(1, await e.LeerAsync(db => db.UserRoles.CountAsync(r => r.UserId == id)));
        Assert.Equal(1, await NumeroBitacorasAsync(id, "Crear usuario"));
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Recepcionista", 403)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task RutasAdministrativas_ExigenTokenYRol(string? rol, int estado)
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, rol ?? "Cliente");
        string? jwt = rol is null ? null : await e.TokenAsync(u.Correo, e.Clave);
        var esperado = (HttpStatusCode)estado;
        Assert.Equal(esperado, await EstadoAsync(HttpMethod.Get, Config, null, jwt));
        Assert.Equal(esperado, await EstadoAsync(HttpMethod.Patch, Config, new { umbralDias = 10 }, jwt));
        Assert.Equal(esperado, await EstadoAsync(HttpMethod.Get, Usuarios + "/" + u.Id, null, jwt));
        Assert.Equal(esperado, await EstadoAsync(HttpMethod.Put, Usuarios + "/" + u.Id,
            new { nombre = "Otros datos", correo = u.Correo, rol = "Administrador" }, jwt));
        Assert.Equal(esperado, await EstadoAsync(HttpMethod.Patch, Usuarios + "/" + u.Id + "/inactivar", null, jwt));
        Assert.Equal(0, await NumeroBitacorasAsync(u.Id, "Editar usuario"));
        Assert.Equal(0, await NumeroBitacorasAsync(u.Id, "Inactivar usuario"));
    }

    [Fact]
    public async Task Editar_RespetaHashSiSeOmiteClave_CambioDeRolCorreoYClaveInvalidaTokensPrevios()
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, "Recepcionista");
        string ruta = Usuarios + "/" + u.Id, token = await e.TokenAsync(u.Correo, e.Clave);
        string? hash = await e.LeerAsync(db => db.Users.Where(x => x.Id == u.Id).Select(x => x.PasswordHash).SingleAsync());
        var nombre = new { nombre = "Nombre actualizado", correo = u.Correo, rol = u.Rol };
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta, nombre, admin));
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta, nombre, admin));
        Assert.Equal(1, await NumeroBitacorasAsync(u.Id, "Editar usuario"));
        Assert.True(hash == await e.LeerAsync(db => db.Users.Where(x => x.Id == u.Id).Select(x => x.PasswordHash).SingleAsync()));
        Assert.Equal(HttpStatusCode.NoContent, await EstadoAsync(HttpMethod.Get, Sesion, null, token));

        string correoNuevo = CorreoNuevo();
        var rol = new { nombre = nombre.nombre, correo = correoNuevo, rol = "Mecánico" };
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta, rol, admin));
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Get, Sesion, null, token));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginEstadoAsync(u.Correo, e.Clave));
        string tokenMecanico = await e.TokenAsync(correoNuevo, e.Clave);
        Assert.Equal(HttpStatusCode.Forbidden, await EstadoAsync(HttpMethod.Get, Config, null, tokenMecanico));
        var vinculos = await e.LeerAsync(db => (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                                               where ur.UserId == u.Id select r.Name).ToArrayAsync());
        Assert.Equal("Mecánico", Assert.Single(vinculos));

        string nuevaClave = "Rotada9" + Guid.NewGuid().ToString("N");
        var cambio = new { nombre = rol.nombre, correo = correoNuevo, rol = rol.rol, contrasena = nuevaClave };
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta, cambio, admin));
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Get, Sesion, null, tokenMecanico));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginEstadoAsync(correoNuevo, e.Clave));
        Assert.Equal(HttpStatusCode.OK, await LoginEstadoAsync(correoNuevo, nuevaClave));
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta, cambio, admin));
        Assert.Equal(3, await NumeroBitacorasAsync(u.Id, "Editar usuario"));
        Assert.False(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Detalle != null && b.Detalle.Contains(nuevaClave))));
    }

    [Fact]
    public async Task Inactivar_EsIdempotente_ConservaVinculos_YRevocaTodasLasSesiones()
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, "Cliente");
        string t1 = await e.TokenAsync(u.Correo, e.Clave), t2 = await e.TokenAsync(u.Correo, e.Clave);
        string identificacion = "M1-" + u.Id;
        await e.LeerAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.Clientes(Identificacion,Nombre,Telefono,Correo,Activo,UsuarioId)
            VALUES({identificacion},'Cliente M1','88881111',{u.Correo},1,{u.Id})
            """));
        string ruta = Usuarios + "/" + u.Id;
        Assert.Equal(HttpStatusCode.NoContent, await EstadoAsync(HttpMethod.Patch, ruta + "/inactivar", null, admin));
        Assert.Equal(HttpStatusCode.NoContent, await EstadoAsync(HttpMethod.Patch, ruta + "/inactivar", null, admin));
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Get, Sesion, null, t1));
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Post, "/api/auth/renovar", null, t2));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginEstadoAsync(u.Correo, e.Clave));
        using var detalle = await e.EnviarAsync(HttpMethod.Get, ruta, null, admin);
        detalle.EnsureSuccessStatusCode();
        Assert.False((await detalle.Content.ReadFromJsonAsync<UsuarioConsulta>())!.Activo);
        Assert.True(await e.LeerAsync(db => db.Clientes.AnyAsync(c => c.UsuarioId == u.Id)));
        Assert.Equal(1, await e.LeerAsync(db => db.UserRoles.CountAsync(r => r.UserId == u.Id)));
        Assert.Equal(2, await e.LeerAsync(db => db.SesionesUsuario.CountAsync(s => s.UsuarioId == u.Id && s.FechaRevocacionUtc != null)));
        Assert.Equal(1, await NumeroBitacorasAsync(u.Id, "Inactivar usuario"));
    }

    [Fact]
    public async Task Edicion_ValidaDuplicadosEntradasYUsuarioInexistente()
    {
        string admin = await AdminAsync();
        var uno = await CrearAsync(admin, "Cliente");
        var dos = await CrearAsync(admin, "Mecánico");
        string ruta = Usuarios + "/" + uno.Id;
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(HttpMethod.Put, ruta,
            new { nombre = "Otro", correo = dos.Correo.ToUpperInvariant(), rol = "Administrador" }, admin));
        foreach (var invalida in new object[]
        {
            new { nombre = " ", correo = uno.Correo, rol = "Cliente" },
            new { nombre = "Otro", correo = "sin-correo", rol = "Cliente" },
            new { nombre = "Otro", correo = uno.Correo, rol = "Supervisor" },
            new { nombre = "Otro", correo = uno.Correo, rol = "Cliente", contrasena = "sinnumeros" },
            new { nombre = "Otro", correo = uno.Correo, rol = "Cliente", activo = true }
        })
            Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, ruta, invalida, admin));
        var valida = new { nombre = uno.Nombre, correo = uno.Correo, rol = uno.Rol };
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Put, Usuarios + "/2147483647", valida, admin));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Patch, Usuarios + "/2147483647/inactivar", null, admin));
        Assert.Equal(0, await NumeroBitacorasAsync(uno.Id, "Editar usuario"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FalloEnBitacora_DejaIdentidadRolYSesionComoAntes(bool editar)
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, "Cliente");
        string token = await e.TokenAsync(u.Correo, e.Clave);
        string ruta = Usuarios + "/" + u.Id, accion = editar ? "Editar usuario" : "Inactivar usuario";
        e.Fallo.Accion = accion;
        try
        {
            var estado = editar ? await EstadoAsync(HttpMethod.Put, ruta,
                new { nombre = "Cambio", correo = CorreoNuevo(), rol = "Administrador", contrasena = "A" + e.Clave }, admin)
                : await EstadoAsync(HttpMethod.Patch, ruta + "/inactivar", null, admin);
            Assert.Equal(HttpStatusCode.InternalServerError, estado);
        }
        finally { e.Fallo.Accion = null; }
        Assert.Equal(u.Id, e.Fallo.EntidadId);
        Assert.Equal(0, await NumeroBitacorasAsync(u.Id, accion));
        using var detalle = await e.EnviarAsync(HttpMethod.Get, ruta, null, admin);
        detalle.EnsureSuccessStatusCode();
        var actual = (await detalle.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
        Assert.Equal((u.Nombre,u.Correo,u.Rol,true), (actual.Nombre,actual.Correo,actual.Rol,actual.Activo));
        Assert.Equal(HttpStatusCode.NoContent, await EstadoAsync(HttpMethod.Get, Sesion, null, token));
        Assert.Equal(HttpStatusCode.OK, await LoginEstadoAsync(u.Correo, e.Clave));
    }

    [Fact]
    public async Task CincoFallosSimultaneos_BloqueanLaCuentaDiezMinutos()
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, "Cliente");
        var antes = DateTimeOffset.UtcNow;
        var fallos = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => LoginEstadoAsync(u.Correo, "Error" + i)));
        Assert.All(fallos, estado => Assert.Equal(HttpStatusCode.Unauthorized, estado));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginEstadoAsync(u.Correo, e.Clave));
        var bloqueo = await e.LeerAsync(db => db.Users.Where(x => x.Id == u.Id).Select(x => x.LockoutEnd).SingleAsync());
        Assert.NotNull(bloqueo);
        Assert.InRange(bloqueo!.Value, antes.AddMinutes(10).AddSeconds(-1), DateTimeOffset.UtcNow.AddMinutes(10).AddSeconds(1));
        Assert.False(await e.LeerAsync(db => db.SesionesUsuario.AnyAsync(s => s.UsuarioId == u.Id)));
    }

    [Fact]
    public async Task Configuracion_GuardaSoloClavesPermitidas_Audita_YNoDuplicaAlRepetir()
    {
        string admin = await AdminAsync();
        var cambio = new { ivaPorcentaje = 13.25m, umbralKm = 501, umbralDias = 16, datosTaller = "Taller de prueba",
            smtp = new { host = "localhost", puerto = 2525, remitente = "taller@pitstop.example" } };
        int antes = await AuditoriasConfigAsync();
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Patch, Config, cambio, admin));
        int despues = await AuditoriasConfigAsync();
        Assert.True(despues > antes);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Patch, Config, cambio, admin));
        Assert.Equal(despues, await AuditoriasConfigAsync());
        using var r = await e.EnviarAsync(HttpMethod.Get, Config, null, admin);
        r.EnsureSuccessStatusCode();
        var json = await r.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(13.25m, raiz.GetProperty("ivaPorcentaje").GetDecimal());
        Assert.Equal(501, raiz.GetProperty("umbralKm").GetInt32());
        Assert.Equal(16, raiz.GetProperty("umbralDias").GetInt32());
        Assert.Equal("Taller de prueba", raiz.GetProperty("datosTaller").GetString());
        Assert.Equal(new[] { "host", "puerto", "remitente" }, raiz.GetProperty("smtp").EnumerateObject().Select(x => x.Name).OrderBy(x=>x).ToArray());
        Assert.DoesNotContain("Smtp:", json);
        Assert.Equal("Smtp:Contrasena", await e.LeerAsync(db => db.Configuraciones.Where(c => c.Clave == "SMTP_CONTRASENA_REF")
            .Select(c => c.Valor).SingleAsync()));
        var idAdmin = await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync());
        Assert.True(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Entidad == "Configuracion" && b.UsuarioId == idAdmin
            && b.EntidadId == 0 && b.Detalle == "Clave: IVA_PORCENTAJE" && b.Fecha > DateTime.UnixEpoch)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"ivaPorcentaje\":-1}")]
    [InlineData("{\"ivaPorcentaje\":100.01}")]
    [InlineData("{\"ivaPorcentaje\":13.125}")]
    [InlineData("{\"umbralKm\":-1}")]
    [InlineData("{\"umbralDias\":1.5}")]
    [InlineData("{\"datosTaller\":\" \"}")]
    [InlineData("{\"smtp\":{\"host\":\"smtp://ejemplo\",\"puerto\":25,\"remitente\":\"a@b.example\"}}")]
    [InlineData("{\"smtp\":{\"host\":\"localhost\",\"puerto\":65536,\"remitente\":\"a@b.example\"}}")]
    [InlineData("{\"smtp\":{\"host\":\"localhost\",\"puerto\":25,\"remitente\":\"invalido\"}}")]
    [InlineData("{\"smtp\":{\"host\":\"localhost\",\"puerto\":25,\"remitente\":\"a@b.example\",\"contrasena\":\"x\"}}")]
    public async Task ConfiguracionInvalida_Devuelve400YConservaElEstado(string entrada)
    {
        string admin = await AdminAsync();
        using var doc = JsonDocument.Parse(entrada);
        var antes = await LeerConfigAsync(admin);
        int logs = await AuditoriasConfigAsync();
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Patch, Config, doc.RootElement, admin));
        Assert.Equal(antes, await LeerConfigAsync(admin));
        Assert.Equal(logs, await AuditoriasConfigAsync());
    }

    [Fact]
    public async Task Configuracion_CambiosConcurrentesEnClavesDistintas_ConservanAmbos_YLimitesSonInclusivos()
    {
        string admin = await AdminAsync();
        var respuestas = await Task.WhenAll(EstadoAsync(HttpMethod.Patch, Config, new { ivaPorcentaje = 0 }, admin),
            EstadoAsync(HttpMethod.Patch, Config, new { umbralKm = 0, umbralDias = 0 }, admin));
        Assert.All(respuestas, s => Assert.Equal(HttpStatusCode.OK, s));
        using var doc = JsonDocument.Parse(await LeerConfigAsync(admin));
        Assert.Equal(0m, doc.RootElement.GetProperty("ivaPorcentaje").GetDecimal());
        Assert.Equal(0, doc.RootElement.GetProperty("umbralKm").GetInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("umbralDias").GetInt32());
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Patch, Config, new { ivaPorcentaje = 100 }, admin));
    }

    [Fact]
    public async Task Configuracion_FalloSql_RevierteInclusoUnCambioDeVariosParametros()
    {
        string admin = await AdminAsync();
        var antes = await LeerConfigAsync(admin);
        int bitacoras = await AuditoriasConfigAsync();
        e.Fallo.Accion = "Cambiar configuración";
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, await EstadoAsync(HttpMethod.Patch, Config,
                new { datosTaller = Guid.NewGuid().ToString("N"), umbralDias = 71 }, admin));
        }
        finally { e.Fallo.Accion = null; }
        Assert.True(e.Fallo.BitacoraVisible);
        Assert.Equal(antes, await LeerConfigAsync(admin));
        Assert.Equal(bitacoras, await AuditoriasConfigAsync());
    }

    [Fact]
    public async Task VolverAlRolOriginal_NoReactivaElTokenAnterior()
    {
        string admin = await AdminAsync();
        var u = await CrearAsync(admin, "Administrador");
        string tokenViejo = await e.TokenAsync(u.Correo, e.Clave);
        string ruta = Usuarios + "/" + u.Id;
        foreach (var rol in new[] { "Cliente", "Administrador" })
        {
            Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, ruta,
                new { nombre = u.Nombre, correo = u.Correo, rol }, admin));
            Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Get, Config, null, tokenViejo));
        }
        string actual = await e.TokenAsync(u.Correo, e.Clave);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, Config, null, actual));
    }

    [Fact]
    public async Task CambiarIva_ConservaPorcentajeImportesYDetalleDeUnaFacturaYaEmitida()
    {
        string admin = await AdminAsync();
        await e.LeerAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            int autor = await db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.Clientes(Identificacion, Nombre, Telefono, Correo, Activo)
                  VALUES ('M1-F', 'Cliente fiscal de prueba', '88881111', 'factura@pitstop.example', 1);
                DECLARE @cliente int = CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.Vehiculos(Placa, Marca, Modelo, Anio, Color, Combustible, KilometrajeActual, ClienteId, Activo)
                  VALUES ('M1FACT', 'Toyota', 'Echo', 2001, 'Azul', 'Gasolina', 1000, @cliente, 1);
                DECLARE @vehiculo int = CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.OrdenesTrabajo(Numero, VehiculoId, ClienteId, CreadaPorId, Estado, KmIngreso, Motivo, FechaCreacion)
                  VALUES ('OT-000001', @vehiculo, @cliente, {autor}, 'Lista para entrega', 1000, 'Repuesto', SYSUTCDATETIME());
                DECLARE @orden int = CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.OrdenesDetalle(OrdenId, Tipo, Descripcion, Cantidad, PrecioUnitario)
                  VALUES (@orden, 'Repuesto', 'Filtro', 1, 100);
                INSERT dbo.Facturas(Numero, OrdenId, ClienteId, FechaEmision, Subtotal, PorcentajeIva, MontoIva, Total, Estado, EmitidaPorId)
                  VALUES ('PIT-000001', @orden, @cliente, SYSUTCDATETIME(), 100, 13, 13, 113, 'Pendiente', {autor});
                DECLARE @factura int = CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.FacturasDetalle(FacturaId, Descripcion, Cantidad, PrecioUnitario, TotalLinea)
                  VALUES (@factura, 'Filtro', 1, 100, 100);
                """);
            await tx.CommitAsync();
            return true;
        });
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Patch, Config, new { ivaPorcentaje = 7.5m }, admin));
        var f = await e.LeerAsync(db => db.Facturas.AsNoTracking().SingleAsync(x => x.Numero == "PIT-000001"));
        Assert.Equal((100m, 13m, 13m, 113m), (f.Subtotal, f.PorcentajeIva, f.MontoIva, f.Total));
        var linea = await e.LeerAsync(db => db.FacturasDetalle.AsNoTracking().SingleAsync(l => l.FacturaId == f.Id));
        Assert.Equal(("Filtro", 1m, 100m, 100m), (linea.Descripcion, linea.Cantidad, linea.PrecioUnitario, linea.TotalLinea));
    }

    [Fact]
    public async Task OpenApi_IdentificaBearerYPermiteProbarLoginEnSwaggerLocal()
    {
        await e.IniciarAsync();
        using var interfaz = await e.EnviarAsync(HttpMethod.Get, "/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, interfaz.StatusCode);
        using var r = await e.EnviarAsync(HttpMethod.Get, "/openapi/v1.json");
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var raiz = doc.RootElement;
        Assert.Equal("bearer", raiz.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString());
        var paths = raiz.GetProperty("paths");
        var login = paths.GetProperty("/api/auth/login").GetProperty("post");
        Assert.False(login.TryGetProperty("security", out var seguridad) && seguridad.GetArrayLength() > 0);
        foreach (var (ruta, metodo) in new[] { ("/api/usuarios/{id}", "put"), ("/api/usuarios/{id}/inactivar", "patch"),
            (Config, "get"), (Config, "patch") })
            Assert.True(paths.GetProperty(ruta).GetProperty(metodo).GetProperty("security")[0].TryGetProperty("Bearer", out _));
    }

    private async Task<string> AdminAsync()
    {
        await e.IniciarAsync();
        return await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
    }

    private static string CorreoNuevo() => Guid.NewGuid().ToString("N") + "@pitstop.example";
    private object DatosAlta(string correo, string rol) => new { nombre = "Cuenta de prueba", correo, rol, contrasena = e.Clave };
    private async Task<UsuarioConsulta> CrearAsync(string jwt, string rol, string? correo = null)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Usuarios, DatosAlta(correo ?? CorreoNuevo(), rol), jwt);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
    }

    private async Task<HttpStatusCode> EstadoAsync(HttpMethod metodo, string ruta, object? cuerpo, string? jwt = null)
    {
        using var r = await e.EnviarAsync(metodo, ruta, cuerpo, jwt);
        return r.StatusCode;
    }

    private Task<HttpStatusCode> LoginEstadoAsync(string correo, string clave) =>
        EstadoAsync(HttpMethod.Post, "/api/auth/login", new { correo, contrasena = clave });

    private async Task<string> LeerConfigAsync(string admin)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Config, null, admin);
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadAsStringAsync();
    }

    private Task<int> NumeroBitacorasAsync(int id, string accion) => e.LeerAsync(db =>
        db.Bitacoras.CountAsync(b => b.Entidad == "Usuario" && b.EntidadId == id && b.Accion == accion));
    private Task<int> AuditoriasConfigAsync() => e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Configuracion"));
}
