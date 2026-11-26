using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Clientes;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Clientes;

// Reutiliza el host y el catálogo temporal de integración que ya se probaron en M1.
// Cada caso genera identificaciones y cuentas propias dentro de ese catálogo.
public sealed class CreacionClientesSqlTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    public async Task RolAutorizado_CreaClienteActivoConBitacora(string rol)
    {
        int autor = await ActorAsync(rol);
        var solicitud = Valida();
        var creado = await GuardarAsync(solicitud, autor);
        Assert.True(creado.Id > 0 && creado.Activo);
        Assert.Equal(solicitud.Identificacion, creado.Identificacion);
        Assert.Null(creado.UsuarioId);
        var fila = await e.LeerAsync(db => db.Clientes.AsNoTracking().SingleAsync(c => c.Id == creado.Id));
        Assert.Equal((solicitud.Nombre, solicitud.Telefono, solicitud.Correo, solicitud.Direccion),
            (fila.Nombre, fila.Telefono, fila.Correo, fila.Direccion));
        var bitacora = await e.LeerAsync(db => db.Bitacoras.AsNoTracking()
            .SingleAsync(b => b.Entidad == "Cliente" && b.EntidadId == creado.Id));
        Assert.Equal(autor, bitacora.UsuarioId);
        Assert.Equal("Crear cliente", bitacora.Accion);
        Assert.Equal("Alta de cliente.", bitacora.Detalle);
        Assert.True(bitacora.Fecha > DateTime.UnixEpoch);
    }

    [Fact]
    public async Task VariosClientesSinUsuario_PuedenCompartirCorreoDeContacto()
    {
        int autor = await ActorAsync("Administrador");
        var uno = Valida();
        var dos = Valida();
        dos.Correo = uno.Correo;
        var a = await GuardarAsync(uno, autor);
        var b = await GuardarAsync(dos, autor);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Null(a.UsuarioId);
        Assert.Null(b.UsuarioId);
    }

    [Fact]
    public async Task VinculaCuentaCliente_PermiteUnCorreoDeContactoDistinto()
    {
        int autor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var s = Valida();
        s.UsuarioId = cuenta.Id;
        var c = await GuardarAsync(s, autor);
        Assert.Equal(cuenta.Id, c.UsuarioId);
        Assert.NotEqual(cuenta.Correo, c.Correo);
    }

    [Fact]
    public async Task UsuarioInexistente_RechazaSinCrearCliente()
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        s.UsuarioId = int.MaxValue;
        await RechazoAsync(s, autor, MotivoErrorClientes.DatosInvalidos);
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    [InlineData("Mecánico")]
    public async Task CuentaDeOtroRol_RechazaElVinculo(string rol)
    {
        int autor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync(rol);
        var s = Valida();
        s.UsuarioId = cuenta.Id;
        await RechazoAsync(s, autor, MotivoErrorClientes.DatosInvalidos);
    }

    [Fact]
    public async Task CuentaClienteInactiva_RechazaElVinculo()
    {
        int autor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        await InactivarCuentaAsync(cuenta.Id);
        var s = Valida();
        s.UsuarioId = cuenta.Id;
        await RechazoAsync(s, autor, MotivoErrorClientes.DatosInvalidos);
    }

    [Theory]
    [InlineData("Cliente")]
    [InlineData("Mecánico")]
    public async Task AutorDeOtroRol_NoPuedeRegistrar(string rol)
    {
        int autor = await ActorAsync(rol);
        await RechazoAsync(Valida(), autor, MotivoErrorClientes.SinPermiso);
    }

    [Fact]
    public async Task AutorInactivo_NoPuedeRegistrar()
    {
        var cuenta = await CuentaAsync("Recepcionista");
        await InactivarCuentaAsync(cuenta.Id);
        await RechazoAsync(Valida(), cuenta.Id, MotivoErrorClientes.SinPermiso);
    }

    [Fact]
    public async Task IdentificacionRepetida_RechazaInclusoSiElClienteEstaInactivo()
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        var c = await GuardarAsync(s, autor);
        await e.LeerAsync(db => db.Clientes.Where(x => x.Id == c.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Activo, false)));
        var error = await Assert.ThrowsAsync<ErrorClientes>(() => GuardarAsync(s, autor));
        Assert.Equal(MotivoErrorClientes.Conflicto, error.Motivo);
        Assert.Equal(1, await e.LeerAsync(db => db.Clientes.CountAsync(x => x.Identificacion == s.Identificacion)));
        Assert.Equal(1, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Cliente" && b.EntidadId == c.Id)));
    }

    [Fact]
    public async Task CuentaYaVinculada_NoPuedeAsignarseAOtroCliente()
    {
        int autor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var a = Valida();
        a.UsuarioId = cuenta.Id;
        var primero = await GuardarAsync(a, autor);
        var segundo = Valida();
        segundo.UsuarioId = cuenta.Id;
        await RechazoAsync(segundo, autor, MotivoErrorClientes.Conflicto);
        Assert.Equal(primero.Id, await e.LeerAsync(db => db.Clientes.Where(c => c.UsuarioId == cuenta.Id).Select(c => c.Id).SingleAsync()));
    }

    [Fact]
    public async Task ServicioRecortaTextos_YConservaTelefonoYCorreoDeContacto()
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        string identificacion = s.Identificacion, correo = s.Correo;
        s.Identificacion = "  " + identificacion + " ";
        s.Nombre = " Cliente prueba ";
        s.Correo = " " + correo + " ";
        s.Direccion = " ";
        var c = await GuardarAsync(s, autor);
        Assert.Equal((identificacion, "Cliente prueba", "88881111", correo),
            (c.Identificacion, c.Nombre, c.Telefono, c.Correo));
        Assert.Null(c.Direccion);
    }

    [Theory]
    [InlineData("8888111", "contacto@pitstop.example")]
    [InlineData("88881111", "correo-invalido")]
    public async Task FormatoInvalido_SeRechazaAntesDeGuardar(string telefono, string correo)
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        s.Telefono = telefono;
        s.Correo = correo;
        await RechazoAsync(s, autor, MotivoErrorClientes.DatosInvalidos);
    }

    [Fact]
    public async Task FalloSqlAlGuardarBitacora_RevierteClienteYBitacora_PermiteReintentar()
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        e.Fallo.Accion = "Crear cliente";
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => GuardarAsync(s, autor));
        }
        finally { e.Fallo.Accion = null; }
        int id = e.Fallo.EntidadId, idBitacora = e.Fallo.BitacoraId;
        Assert.True(e.Fallo.BitacoraVisible);
        Assert.True(id > 0 && idBitacora > 0);
        Assert.False(await e.LeerAsync(db => db.Clientes.AnyAsync(c => c.Id == id || c.Identificacion == s.Identificacion)));
        Assert.False(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == idBitacora)));
        var reintento = await GuardarAsync(s, autor);
        Assert.True(reintento.Id > 0);
        Assert.Equal(1, await e.LeerAsync(db => db.Clientes.CountAsync(c => c.Identificacion == s.Identificacion)));
    }

    [Fact]
    public async Task AltasSimultaneas_ConMismaIdentificacion_CreanUnSoloCliente()
    {
        int autor = await ActorAsync("Administrador");
        var s = Valida();
        var resultados = await Task.WhenAll(IntentarAsync(s, autor), IntentarAsync(s, autor));
        Assert.Equal(1, resultados.Count(x => x is null));
        Assert.Equal(1, resultados.Count(x => x == MotivoErrorClientes.Conflicto));
        int id = await e.LeerAsync(db => db.Clientes.Where(c => c.Identificacion == s.Identificacion).Select(c => c.Id).SingleAsync());
        Assert.Equal(1, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Cliente" && b.EntidadId == id)));
    }

    [Fact]
    public async Task AltasSimultaneas_ConMismaCuenta_ConservanUnSoloVinculo()
    {
        int autor = await ActorAsync("Administrador");
        var cuenta = await CuentaAsync("Cliente");
        var a = Valida();
        var b = Valida();
        a.UsuarioId = cuenta.Id;
        b.UsuarioId = cuenta.Id;
        var resultados = await Task.WhenAll(IntentarAsync(a, autor), IntentarAsync(b, autor));
        Assert.Equal(1, resultados.Count(x => x is null));
        Assert.Equal(1, resultados.Count(x => x == MotivoErrorClientes.Conflicto));
        Assert.Equal(1, await e.LeerAsync(db => db.Clientes.CountAsync(c => c.UsuarioId == cuenta.Id)));
    }

    private Task<ClienteConsulta> GuardarAsync(CrearClienteSolicitud s, int autor) =>
        e.LeerAsync(db => new ServicioCreacionClientes(new ClientesCreacionRepositorio(db, TimeProvider.System))
            .CrearAsync(s, autor, CancellationToken.None));

    private async Task<MotivoErrorClientes?> IntentarAsync(CrearClienteSolicitud s, int autor)
    {
        try { await GuardarAsync(s, autor); return null; }
        catch (ErrorClientes error) { return error.Motivo; }
    }

    private async Task RechazoAsync(CrearClienteSolicitud s, int autor, MotivoErrorClientes motivo)
    {
        var error = await Assert.ThrowsAsync<ErrorClientes>(() => GuardarAsync(s, autor));
        Assert.Equal(motivo, error.Motivo);
        Assert.False(await e.LeerAsync(db => db.Clientes.AnyAsync(c => c.Identificacion == s.Identificacion)));
    }

    private async Task<int> ActorAsync(string rol)
    {
        await e.IniciarAsync();
        if (rol != "Administrador") return (await CuentaAsync(rol)).Id;
        return await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync());
    }

    private async Task<UsuarioConsulta> CuentaAsync(string rol)
    {
        await e.IniciarAsync();
        string jwt = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new
        {
            nombre = "Cuenta pruebas clientes", correo = Guid.NewGuid().ToString("N") + "@pitstop.example",
            rol, contrasena = e.Clave
        }, jwt);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
    }

    private async Task InactivarCuentaAsync(int id)
    {
        string jwt = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        using var r = await e.EnviarAsync(HttpMethod.Patch, "/api/usuarios/" + id + "/inactivar", null, jwt);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static CrearClienteSolicitud Valida() => new()
    {
        Identificacion = Guid.NewGuid().ToString("N")[..30], Nombre = "Cliente prueba", Telefono = "88881111",
        Correo = "contacto@pitstop.example", Direccion = "Dirección de prueba"
    };
}
