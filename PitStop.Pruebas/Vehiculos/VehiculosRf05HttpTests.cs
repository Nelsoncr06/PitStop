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
using PitStop.Entidades.DTOs.Vehiculos;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Vehiculos;

public sealed class VehiculosRf05HttpTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Ruta = "/api/vehiculos";

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Recepcionista")]
    public async Task RolesAutorizados_CompletanElCiclo_ConBitacoraSinDuplicados(string rol)
    {
        var actor = await ActorAsync(rol);
        var a = await ClienteAsync(actor.Token);
        var b = await ClienteAsync(actor.Token);
        var v = await NuevoAsync(a.Id, actor.Token);
        Assert.True(v.Activo);
        var s = Editar(v); s.Modelo = "Modelo editado"; s.KilometrajeActual = 1100;
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, actor.Token));
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, actor.Token));
        Assert.Equal(HttpStatusCode.OK, await TransferirAsync(v.Id, b.Id, actor.Token));
        Assert.Equal(HttpStatusCode.OK, await TransferirAsync(v.Id, b.Id, actor.Token));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(v.Id, actor.Token));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(v.Id, actor.Token));
        var actual = await DetalleAsync(v.Id, actor.Token);
        Assert.Equal((b.Id, "Modelo editado", 1100, false), (actual.ClienteId, actual.Modelo, actual.KilometrajeActual, actual.Activo));
        foreach (string accion in new[] { "Crear vehículo", "Editar vehículo", "Transferir vehículo", "Inactivar vehículo" })
        {
            Assert.Equal(1, await LogsAsync(v.Id, accion));
            Assert.True(await e.LeerAsync(db => db.Bitacoras.AnyAsync(x => x.Entidad == "Vehiculo"
                && x.EntidadId == v.Id && x.Accion == accion && x.UsuarioId == actor.Id)));
        }
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task SinPermiso_NoEscribeEnNingunaRuta(string? rol, int esperado)
    {
        var admin = await ActorAsync("Administrador"); var c = await ClienteAsync(admin.Token);
        var v = await NuevoAsync(c.Id, admin.Token);
        string? token = rol is null ? null : (await ActorAsync(rol)).Token;
        Assert.Equal((HttpStatusCode)esperado, await EstadoAsync(HttpMethod.Post, Ruta, Crear(c.Id), token));
        Assert.Equal((HttpStatusCode)esperado, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, Editar(v), token));
        Assert.Equal((HttpStatusCode)esperado, await TransferirAsync(v.Id, c.Id, token));
        Assert.Equal((HttpStatusCode)esperado, await BajaAsync(v.Id, token));
        Assert.True((await DetalleAsync(v.Id, admin.Token)).Activo);
        Assert.Equal(1, await e.LeerAsync(db => db.Bitacoras.CountAsync(b => b.Entidad == "Vehiculo" && b.EntidadId == v.Id)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/1")]
    public async Task ConsultaSinToken_Devuelve401(string sufijo) =>
        Assert.Equal(HttpStatusCode.Unauthorized, await EstadoAsync(HttpMethod.Get, Ruta + sufijo));

    [Theory]
    [InlineData("placa")]
    [InlineData("placaLarga")]
    [InlineData("marca")]
    [InlineData("modelo")]
    [InlineData("anioMinimo")]
    [InlineData("anioFuturo")]
    [InlineData("anioAusente")]
    [InlineData("color")]
    [InlineData("combustible")]
    [InlineData("kmNegativo")]
    [InlineData("kmAusente")]
    [InlineData("clienteCero")]
    [InlineData("clienteAusente")]
    public async Task AltaInvalida_Devuelve400_SinVehiculoNiBitacora(string campo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var s = Crear(c.Id); string placa = s.Placa;
        switch (campo)
        {
            case "placa": s.Placa = " "; break;
            case "placaLarga": s.Placa = new string('A', 21); break;
            case "marca": s.Marca = " "; break;
            case "modelo": s.Modelo = " "; break;
            case "anioMinimo": s.Anio = 1949; break;
            case "anioFuturo": s.Anio = DateTime.Now.Year + 2; break;
            case "anioAusente": s.Anio = null; break;
            case "color": s.Color = " "; break;
            case "combustible": s.Combustible = " "; break;
            case "kmNegativo": s.KilometrajeActual = -1; break;
            case "kmAusente": s.KilometrajeActual = null; break;
            case "clienteCero": s.ClienteId = 0; break;
            case "clienteAusente": s.ClienteId = null; break;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Ruta, s, a.Token));
        Assert.False(await e.LeerAsync(db => db.Vehiculos.AnyAsync(v => v.Placa == placa)));
    }

    [Theory]
    [InlineData(1950)]
    [InlineData(0)]
    public async Task AnioLimiteYKilometrajeCero_SeAceptan(int anio)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var s = Crear(c.Id); s.Anio = anio == 0 ? DateTime.Now.Year + 1 : anio; s.KilometrajeActual = 0;
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, a.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var v = (await r.Content.ReadFromJsonAsync<VehiculoConsulta>())!;
        Assert.Equal(s.Anio!.Value, v.Anio); Assert.Equal(0, v.KilometrajeActual);
        Assert.NotNull(r.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, r.Headers.Location!.ToString(), null, a.Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PropietarioInexistenteOInactivo_NoAdmiteAltaNiTransferencia(bool inactivo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var v = await NuevoAsync(c.Id, a.Token); int destino = int.MaxValue;
        if (inactivo)
        {
            var b = await ClienteAsync(a.Token); destino = b.Id;
            Assert.Equal(HttpStatusCode.NoContent, await EstadoAsync(HttpMethod.Patch, "/api/clientes/" + b.Id + "/inactivar", null, a.Token));
        }
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Ruta, Crear(destino), a.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await TransferirAsync(v.Id, destino, a.Token));
        Assert.Equal(c.Id, (await DetalleAsync(v.Id, a.Token)).ClienteId);
        Assert.Equal(0, await LogsAsync(v.Id, "Transferir vehículo"));
    }

    [Fact]
    public async Task NormalizaPlacaYEspacios_VinOpcional_SinRestringirSuFormato()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var s = Crear(c.Id); string placa = s.Placa;
        s.Placa = " " + placa.ToLowerInvariant() + " "; s.Marca = " Toyota "; s.Vin = " ";
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, s, a.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var v = (await r.Content.ReadFromJsonAsync<VehiculoConsulta>())!;
        Assert.Equal(placa, v.Placa); Assert.Equal("Toyota", v.Marca); Assert.Null(v.Vin);
        var editar = Editar(v); editar.Vin = " VIN de prueba ";
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, editar, a.Token));
        Assert.Equal("VIN de prueba", (await DetalleAsync(v.Id, a.Token)).Vin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlacaDuplicada_InclusoInactiva_RechazaAltaYEdicion(bool inactiva)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var v = await NuevoAsync(c.Id, a.Token); var otro = await NuevoAsync(c.Id, a.Token);
        if (inactiva) Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(v.Id, a.Token));
        var s = Crear(c.Id); s.Placa = v.Placa.ToLowerInvariant();
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(HttpMethod.Post, Ruta, s, a.Token));
        var editar = Editar(otro); editar.Placa = v.Placa;
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(HttpMethod.Put, Ruta + "/" + otro.Id, editar, a.Token));
        Assert.Equal(otro.Placa, (await DetalleAsync(otro.Id, a.Token)).Placa);
        Assert.Equal(0, await LogsAsync(otro.Id, "Editar vehículo"));
    }

    [Theory]
    [InlineData("marca")]
    [InlineData("modelo")]
    [InlineData("color")]
    [InlineData("combustible")]
    [InlineData("anioFuturo")]
    [InlineData("kmAusente")]
    public async Task EdicionInvalida_NoCambiaLaFicha(string campo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        var s = Editar(v);
        switch (campo)
        {
            case "marca": s.Marca = " "; break;
            case "modelo": s.Modelo = " "; break;
            case "color": s.Color = " "; break;
            case "combustible": s.Combustible = " "; break;
            case "anioFuturo": s.Anio = DateTime.Now.Year + 2; break;
            case "kmAusente": s.KilometrajeActual = null; break;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, a.Token));
        Assert.Equal(JsonSerializer.Serialize(v), JsonSerializer.Serialize(await DetalleAsync(v.Id, a.Token)));
        Assert.Equal(0, await LogsAsync(v.Id, "Editar vehículo"));
    }

    [Theory]
    [InlineData(999, 409)]
    [InlineData(1000, 200)]
    [InlineData(1001, 200)]
    [InlineData(-1, 400)]
    public async Task Kilometraje_RespetaRangoYNoDisminuye(int km, int codigo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        var s = Editar(v); s.KilometrajeActual = km;
        Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, a.Token));
        Assert.Equal(codigo == 200 ? km : 1000, (await DetalleAsync(v.Id, a.Token)).KilometrajeActual);
    }

    [Theory]
    [InlineData("activo")]
    [InlineData("id")]
    [InlineData("autorId")]
    [InlineData("clienteId")]
    public async Task EdicionNoAceptaCamposControladosPorElServidor(string campo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        var campos = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(Editar(v), new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
        campos[campo] = JsonSerializer.SerializeToElement(campo == "activo" ? (object)true : c.Id);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, campos, a.Token));
        Assert.Equal(0, await LogsAsync(v.Id, "Editar vehículo"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task IdNoPositivo_Devuelve400EnTodasLasRutas(int id)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Get, Ruta + "/" + id, null, a.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, Ruta + "/" + id, Editar(v), a.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await BajaAsync(id, a.Token));
        Assert.Equal(HttpStatusCode.BadRequest, await TransferirAsync(id, c.Id, a.Token));
    }

    [Fact]
    public async Task Inexistente_Devuelve404EnTodasLasRutas()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + int.MaxValue, null, a.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Put, Ruta + "/" + int.MaxValue, Editar(v), a.Token));
        Assert.Equal(HttpStatusCode.NotFound, await BajaAsync(int.MaxValue, a.Token));
        Assert.Equal(HttpStatusCode.NotFound, await TransferirAsync(int.MaxValue, c.Id, a.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(null)]
    public async Task TransferenciaRequiereUnIdPositivo(int? destino)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Patch, Ruta + "/" + v.Id + "/propietario", new { clienteId = destino }, a.Token));
        Assert.Equal(c.Id, (await DetalleAsync(v.Id, a.Token)).ClienteId);
    }

    [Theory]
    [InlineData("pagina=0")]
    [InlineData("pagina=-1")]
    [InlineData("tamanoPagina=0")]
    [InlineData("tamanoPagina=101")]
    [InlineData("clienteId=0")]
    [InlineData("activo=incorrecto")]
    public async Task FiltrosInvalidos_Devuelven400(string consulta)
    {
        var a = await ActorAsync("Administrador");
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Get, Ruta + "?" + consulta, null, a.Token));
    }

    [Theory]
    [InlineData("placa")]
    [InlineData("nombre")]
    [InlineData("identificacion")]
    public async Task BusquedaPorCamposDocumentados_EncuentraElVehiculo(string campo)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        string buscar = campo switch { "placa" => v.Placa, "nombre" => c.Nombre, _ => c.Identificacion };
        var p = await ListaAsync($"?clienteId={c.Id}&buscar={Uri.EscapeDataString(buscar)}", a.Token);
        Assert.Equal(1, p.TotalRegistros); Assert.Equal(v.Id, Assert.Single(p.Elementos).Id);
    }

    [Fact]
    public async Task PaginacionYFiltros_OrdenEstableYPaginaFueraDeRango()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var uno = await NuevoAsync(c.Id, a.Token); var dos = await NuevoAsync(c.Id, a.Token);
        var tres = await NuevoAsync(c.Id, a.Token); await BajaAsync(tres.Id, a.Token);
        var p = await ListaAsync($"?clienteId={c.Id}&pagina=2&tamanoPagina=1&activo=true", a.Token);
        Assert.Equal((2, 2, dos.Id), (p.TotalRegistros, p.TotalPaginas, Assert.Single(p.Elementos).Id));
        var inactivos = await ListaAsync($"?clienteId={c.Id}&activo=false", a.Token);
        Assert.Equal(tres.Id, Assert.Single(inactivos.Elementos).Id);
        var vacia = await ListaAsync($"?clienteId={c.Id}&pagina=2147483647&tamanoPagina=100", a.Token);
        Assert.Empty(vacia.Elementos); Assert.Equal(3, vacia.TotalRegistros);
        var normal = await ListaAsync($"?clienteId={c.Id}", a.Token);
        Assert.Equal((1, 20), (normal.Pagina, normal.TamanoPagina));
        Assert.Equal(new[] { uno.Id, dos.Id, tres.Id }, normal.Elementos.Select(x => x.Id).ToArray());
    }

    [Fact]
    public async Task Transferencia_CambiaVisibilidadConLosMismosTokens_SinReescribirHistorial()
    {
        var admin = await ActorAsync("Administrador"); var viejo = await ActorAsync("Cliente"); var nuevo = await ActorAsync("Cliente");
        var c1 = await ClienteAsync(admin.Token, viejo.Id); var c2 = await ClienteAsync(admin.Token, nuevo.Id);
        var v = await NuevoAsync(c1.Id, admin.Token);
        await SembrarHistorialAsync(v.Id, c1.Id, admin.Id);
        string antes = await HistorialAsync(v.Id);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, viejo.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, nuevo.Token));
        Assert.Equal(HttpStatusCode.OK, await TransferirAsync(v.Id, c2.Id, admin.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, viejo.Token));
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, nuevo.Token));
        Assert.Empty((await ListaAsync("?buscar=" + v.Placa, viejo.Token)).Elementos);
        Assert.Equal(v.Id, Assert.Single((await ListaAsync("?buscar=" + v.Placa, nuevo.Token)).Elementos).Id);
        Assert.Empty((await ListaAsync("?clienteId=" + c2.Id, viejo.Token)).Elementos);
        Assert.Equal(antes, await HistorialAsync(v.Id));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(v.Id, admin.Token));
        var s = Editar(await DetalleAsync(v.Id, admin.Token)); s.Color = "Blanco";
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, admin.Token));
        Assert.False((await DetalleAsync(v.Id, admin.Token)).Activo);
        Assert.Equal(antes, await HistorialAsync(v.Id));
        Assert.True(await e.LeerAsync(db => db.Clientes.AnyAsync(c => c.Id == c2.Id && c.Activo)));
    }

    [Fact]
    public async Task Mecanico_SoloConsultaVehiculosDeSusOrdenesSinExponerNuevoPropietario()
    {
        var a = await ActorAsync("Administrador"); var m = await ActorAsync("Mecánico"); var otro = await ActorAsync("Mecánico");
        var c = await ClienteAsync(a.Token); var destino = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        await SembrarHistorialAsync(v.Id, c.Id, a.Id, m.Id);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, m.Token));
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, otro.Token));
        Assert.Equal(v.Id, Assert.Single((await ListaAsync("?buscar=" + v.Placa, m.Token)).Elementos).Id);
        Assert.Empty((await ListaAsync("?buscar=" + v.Placa, otro.Token)).Elementos);
        await TransferirAsync(v.Id, destino.Id, a.Token);
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, m.Token));
        Assert.Empty((await ListaAsync("?buscar=" + v.Placa, m.Token)).Elementos);
    }

    [Fact]
    public async Task ClienteSinVinculo_NoObtieneFichasAjenas()
    {
        var a = await ActorAsync("Administrador"); var cliente = await ActorAsync("Cliente"); var c = await ClienteAsync(a.Token);
        var v = await NuevoAsync(c.Id, a.Token);
        Assert.Empty((await ListaAsync("", cliente.Token)).Elementos);
        Assert.Equal(HttpStatusCode.NotFound, await EstadoAsync(HttpMethod.Get, Ruta + "/" + v.Id, null, cliente.Token));
    }

    [Fact]
    public async Task PropietarioInactivado_PermiteCorregirFichaHistoricaSinReactivarla()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        await EstadoAsync(HttpMethod.Patch, "/api/clientes/" + c.Id + "/inactivar", null, a.Token);
        var s = Editar(v); s.Color = "Negro";
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, s, a.Token));
        Assert.Equal(HttpStatusCode.NoContent, await BajaAsync(v.Id, a.Token));
        Assert.False(await e.LeerAsync(db => db.Clientes.Where(x => x.Id == c.Id).Select(x => x.Activo).SingleAsync()));
    }

    [Theory]
    [InlineData("Crear vehículo")]
    [InlineData("Editar vehículo")]
    [InlineData("Transferir vehículo")]
    [InlineData("Inactivar vehículo")]
    public async Task FalloSqlDespuesDeBitacora_RevierteTodaLaOperacionYPermiteReintento(string accion)
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var destino = await ClienteAsync(a.Token);
        var v = await NuevoAsync(c.Id, a.Token); var alta = Crear(c.Id); var editar = Editar(v); editar.Color = "Rojo";
        string antes = JsonSerializer.Serialize(v);
        async Task<HttpStatusCode> Ejecutar() => accion switch
        {
            "Crear vehículo" => await EstadoAsync(HttpMethod.Post, Ruta, alta, a.Token),
            "Editar vehículo" => await EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, editar, a.Token),
            "Transferir vehículo" => await TransferirAsync(v.Id, destino.Id, a.Token),
            _ => await BajaAsync(v.Id, a.Token)
        };
        e.Fallo.Accion = accion;
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, await Ejecutar());
            Assert.True(e.Fallo.BitacoraVisible);
            Assert.False(await e.LeerAsync(db => db.Bitacoras.AnyAsync(b => b.Id == e.Fallo.BitacoraId)));
            Assert.Equal(antes, JsonSerializer.Serialize(await DetalleAsync(v.Id, a.Token)));
            if (accion == "Crear vehículo") Assert.False(await e.LeerAsync(db => db.Vehiculos.AnyAsync(x => x.Placa == alta.Placa)));
        }
        finally { e.Fallo.Accion = null; }
        Assert.Equal(accion == "Crear vehículo" ? HttpStatusCode.Created : accion == "Inactivar vehículo"
            ? HttpStatusCode.NoContent : HttpStatusCode.OK, await Ejecutar());
    }

    [Fact]
    public async Task AltasConcurrentes_MismaPlaca_UnaSolaFichaYBitacora()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var s = Crear(c.Id);
        var codigos = await Task.WhenAll(EstadoAsync(HttpMethod.Post, Ruta, s, a.Token), EstadoAsync(HttpMethod.Post, Ruta, s, a.Token));
        Assert.Equal(1, codigos.Count(x => x == HttpStatusCode.Created)); Assert.Equal(1, codigos.Count(x => x == HttpStatusCode.Conflict));
        var v = Assert.Single((await ListaAsync("?buscar=" + s.Placa, a.Token)).Elementos);
        Assert.Equal(1, await LogsAsync(v.Id, "Crear vehículo"));
    }

    [Fact]
    public async Task EdicionesConcurrentes_KilometrajeFinalNuncaRetrocede()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        var alto = Editar(v); alto.KilometrajeActual = 2000; var medio = Editar(v); medio.KilometrajeActual = 1500;
        var codigos = await Task.WhenAll(EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, alto, a.Token),
            EstadoAsync(HttpMethod.Put, Ruta + "/" + v.Id, medio, a.Token));
        Assert.All(codigos, x => Assert.True(x is HttpStatusCode.OK or HttpStatusCode.Conflict));
        Assert.Equal(2000, (await DetalleAsync(v.Id, a.Token)).KilometrajeActual);
    }

    [Fact]
    public async Task EdicionesConcurrentes_MismaPlaca_NingunaDuplicacion()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var v1 = await NuevoAsync(c.Id, a.Token); var v2 = await NuevoAsync(c.Id, a.Token);
        string placa = Placa(); var s1 = Editar(v1); s1.Placa = placa; var s2 = Editar(v2); s2.Placa = placa;
        var codigos = await Task.WhenAll(EstadoAsync(HttpMethod.Put, Ruta + "/" + v1.Id, s1, a.Token),
            EstadoAsync(HttpMethod.Put, Ruta + "/" + v2.Id, s2, a.Token));
        Assert.Equal(1, codigos.Count(x => x == HttpStatusCode.OK)); Assert.Equal(1, codigos.Count(x => x == HttpStatusCode.Conflict));
        Assert.Equal(1, await e.LeerAsync(db => db.Vehiculos.CountAsync(x => x.Placa == placa)));
    }

    [Fact]
    public async Task InactivacionesConcurrentes_UnaSolaBitacora()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        var codigos = await Task.WhenAll(BajaAsync(v.Id, a.Token), BajaAsync(v.Id, a.Token));
        Assert.All(codigos, x => Assert.Equal(HttpStatusCode.NoContent, x));
        Assert.Equal(1, await LogsAsync(v.Id, "Inactivar vehículo"));
    }

    [Fact]
    public async Task TransferenciasConcurrentes_ConservanHistorialYUnPropietarioActual()
    {
        var a = await ActorAsync("Administrador"); var c = await ClienteAsync(a.Token);
        var b = await ClienteAsync(a.Token); var d = await ClienteAsync(a.Token); var v = await NuevoAsync(c.Id, a.Token);
        await SembrarHistorialAsync(v.Id, c.Id, a.Id); string antes = await HistorialAsync(v.Id);
        var codigos = await Task.WhenAll(TransferirAsync(v.Id, b.Id, a.Token), TransferirAsync(v.Id, d.Id, a.Token));
        Assert.All(codigos, x => Assert.Equal(HttpStatusCode.OK, x));
        Assert.Contains((await DetalleAsync(v.Id, a.Token)).ClienteId, new[] { b.Id, d.Id });
        Assert.Equal(2, await LogsAsync(v.Id, "Transferir vehículo"));
        Assert.Equal(antes, await HistorialAsync(v.Id));
    }

    private Task<int> LogsAsync(int id, string accion) => e.LeerAsync(db => db.Bitacoras.CountAsync(b =>
        b.Entidad == "Vehiculo" && b.EntidadId == id && b.Accion == accion));
    private async Task<HttpStatusCode> EstadoAsync(HttpMethod metodo, string ruta, object? cuerpo = null, string? token = null)
    {
        using var r = await e.EnviarAsync(metodo, ruta, cuerpo, token); return r.StatusCode;
    }
    private Task<HttpStatusCode> TransferirAsync(int id, int destino, string? token) =>
        EstadoAsync(HttpMethod.Patch, Ruta + "/" + id + "/propietario", new { clienteId = destino }, token);
    private Task<HttpStatusCode> BajaAsync(int id, string? token) => EstadoAsync(HttpMethod.Patch, Ruta + "/" + id + "/inactivar", null, token);
    private async Task<VehiculoConsulta> DetalleAsync(int id, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + "/" + id, null, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<VehiculoConsulta>())!;
    }
    private async Task<PaginaVehiculos> ListaAsync(string consulta, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Get, Ruta + consulta, null, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<PaginaVehiculos>())!;
    }
    private async Task<VehiculoConsulta> NuevoAsync(int clienteId, string token)
    {
        using var r = await e.EnviarAsync(HttpMethod.Post, Ruta, Crear(clienteId), token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode); return (await r.Content.ReadFromJsonAsync<VehiculoConsulta>())!;
    }
    private static string Placa() => "V" + Guid.NewGuid().ToString("N")[..14].ToUpperInvariant();
    private static CrearVehiculoSolicitud Crear(int clienteId) => new()
    {
        Placa = Placa(), Marca = "Toyota", Modelo = "Echo", Anio = 2001, Color = "Azul",
        Combustible = "Gasolina", Vin = null, KilometrajeActual = 1000, ClienteId = clienteId
    };
    private static EditarVehiculoSolicitud Editar(VehiculoConsulta v) => new()
    {
        Placa = v.Placa, Marca = v.Marca, Modelo = v.Modelo, Anio = v.Anio, Color = v.Color,
        Combustible = v.Combustible, Vin = v.Vin, KilometrajeActual = v.KilometrajeActual
    };
    private async Task<ClienteConsulta> ClienteAsync(string token, int? usuarioId = null)
    {
        string sufijo = Guid.NewGuid().ToString("N")[..25];
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/clientes", new
        {
            identificacion = "V" + sufijo, nombre = "Cliente vehículos " + sufijo,
            telefono = "88881111", correo = "vehiculos@pitstop.example", usuarioId
        }, token);
        r.EnsureSuccessStatusCode(); return (await r.Content.ReadFromJsonAsync<ClienteConsulta>())!;
    }
    private async Task<(int Id, string Token)> ActorAsync(string rol)
    {
        await e.IniciarAsync();
        string admin = await e.TokenAsync(EntornoM1Sql.CorreoAdmin, e.Clave);
        if (rol == "Administrador")
            return (await e.LeerAsync(db => db.Users.Where(u => u.Email == EntornoM1Sql.CorreoAdmin).Select(u => u.Id).SingleAsync()), admin);
        string correo = Guid.NewGuid().ToString("N") + "@pitstop.example";
        using var r = await e.EnviarAsync(HttpMethod.Post, "/api/usuarios", new { nombre = "Pruebas RF05", correo, rol, contrasena = e.Clave }, admin);
        r.EnsureSuccessStatusCode(); var u = (await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
        return (u.Id, await e.TokenAsync(correo, e.Clave));
    }

    private Task SembrarHistorialAsync(int vehiculoId, int clienteId, int autorId, int? mecanicoId = null) => e.LeerAsync(async db =>
    {
        string numero = "V" + vehiculoId.ToString("D8");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.OrdenesTrabajo(Numero,VehiculoId,ClienteId,MecanicoId,CreadaPorId,Estado,KmIngreso,Motivo,FechaCreacion,FechaEntrega)
              VALUES ({numero},{vehiculoId},{clienteId},{mecanicoId},{autorId},'Entregada',1000,'Prueba RF05',SYSUTCDATETIME(),SYSUTCDATETIME());
            DECLARE @orden int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesDetalle(OrdenId,Tipo,Descripcion,Cantidad,PrecioUnitario) VALUES (@orden,'Servicio','Servicio RF05',1,100);
            INSERT dbo.Facturas(Numero,OrdenId,ClienteId,FechaEmision,Subtotal,PorcentajeIva,MontoIva,Total,Estado,EmitidaPorId)
              VALUES ({numero},@orden,{clienteId},SYSUTCDATETIME(),100,13,13,113,'Pagada',{autorId});
            DECLARE @factura int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.FacturasDetalle(FacturaId,Descripcion,Cantidad,PrecioUnitario,TotalLinea) VALUES (@factura,'Servicio RF05',1,100,100);
            INSERT dbo.Pagos(FacturaId,Metodo,Monto,FechaPago,RegistradoPorId) VALUES (@factura,'Efectivo',113,SYSUTCDATETIME(),{autorId});
            INSERT dbo.TiposServicio(Nombre,Categoria,PrecioBase,IntervaloKm,Activo) VALUES ({numero},'Preventivo',100,5000,1);
            DECLARE @servicio int = CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.AlertasMantenimiento(VehiculoId,TipoServicioId,Estado,KmVencimiento,FechaCalculo)
              VALUES ({vehiculoId},@servicio,N'Próximo',6000,SYSUTCDATETIME());
            """);
        await tx.CommitAsync(); return true;
    });
    private Task<string> HistorialAsync(int id) => e.LeerAsync(async db => JsonSerializer.Serialize(new
    {
        Ordenes = await db.OrdenesTrabajo.AsNoTracking().Where(o => o.VehiculoId == id).OrderBy(o => o.Id).ToArrayAsync(),
        Detalles = await db.OrdenesDetalle.AsNoTracking().Where(d => db.OrdenesTrabajo.Any(o => o.Id == d.OrdenId && o.VehiculoId == id)).OrderBy(d => d.Id).ToArrayAsync(),
        Facturas = await db.Facturas.AsNoTracking().Where(f => db.OrdenesTrabajo.Any(o => o.Id == f.OrdenId && o.VehiculoId == id)).OrderBy(f => f.Id).ToArrayAsync(),
        Lineas = await db.FacturasDetalle.AsNoTracking().Where(d => db.Facturas.Any(f => f.Id == d.FacturaId && db.OrdenesTrabajo.Any(o => o.Id == f.OrdenId && o.VehiculoId == id))).OrderBy(d => d.Id).ToArrayAsync(),
        Pagos = await db.Pagos.AsNoTracking().Where(p => db.Facturas.Any(f => f.Id == p.FacturaId && db.OrdenesTrabajo.Any(o => o.Id == f.OrdenId && o.VehiculoId == id))).OrderBy(p => p.Id).ToArrayAsync(),
        Alertas = await db.AlertasMantenimiento.AsNoTracking().Where(x => x.VehiculoId == id).OrderBy(x => x.Id).ToArrayAsync()
    }));
}
