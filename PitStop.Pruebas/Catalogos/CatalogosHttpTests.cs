using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Pruebas.Administracion;
using Xunit;

namespace PitStop.Pruebas.Catalogos;

public sealed class CatalogosHttpTests(EntornoM1Sql e) : IClassFixture<EntornoM1Sql>
{
    private const string Obd = "/api/obd/codigos";
    private const string Tipos = "/api/tipos-servicio";
    private static int _codigo = 1000;

    [Theory]
    [InlineData(false, "Administrador")]
    [InlineData(false, "Recepcionista")]
    [InlineData(false, "Mecánico")]
    [InlineData(true, "Administrador")]
    [InlineData(true, "Recepcionista")]
    [InlineData(true, "Mecánico")]
    public async Task RolesDeConsulta_ObtienenDetalleYLista(bool tipo, string rol)
    {
        var a = await ActorAsync("Administrador"); var x = await NuevoAsync(tipo, a.Token);
        var actor = rol == "Administrador" ? a : await ActorAsync(rol);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, Ruta(tipo) + "/" + Id(x), null, actor.Token));
        var pagina = await ListaAsync(tipo, "?busqueda=" + Uri.EscapeDataString(Clave(tipo, x)), actor.Token);
        Assert.Equal(1, pagina.GetProperty("totalRegistros").GetInt32());
        Assert.Equal(Id(x), pagina.GetProperty("elementos")[0].GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Cliente", 403)]
    public async Task SinPermisoDeConsulta_RechazaAmbosCatalogos(string? rol, int codigo)
    {
        var a = await ActorAsync("Administrador"); string? token = rol is null ? null : (await ActorAsync(rol)).Token;
        foreach (bool tipo in new[] { false, true })
        {
            var x = await NuevoAsync(tipo, a.Token);
            Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Get, Ruta(tipo), null, token));
            Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Get, Ruta(tipo) + "/" + Id(x), null, token));
        }
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Recepcionista", 403)]
    [InlineData("Mecánico", 403)]
    [InlineData("Cliente", 403)]
    public async Task SoloAdministrador_EscribeEInicializa(string? rol, int codigo)
    {
        var a = await ActorAsync("Administrador"); string? token = rol is null ? null : (await ActorAsync(rol)).Token;
        foreach (bool tipo in new[] { false, true })
        {
            var x = await NuevoAsync(tipo, a.Token); var s = Datos(tipo, x);
            Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Post, Ruta(tipo), Solicitud(tipo), token));
            Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Put, Ruta(tipo) + "/" + Id(x), s, token));
            Assert.Equal((HttpStatusCode)codigo, await BajaAsync(tipo, Id(x), token));
            Assert.True((await ObtenerAsync(tipo, Id(x), a.Token)).GetProperty("activo").GetBoolean());
            Assert.Equal(1, await TotalLogsAsync(tipo, Id(x)));
        }
        Assert.Equal((HttpStatusCode)codigo, await EstadoAsync(HttpMethod.Post, Obd + "/inicializar", null, token));
    }

    [Theory]
    [InlineData("P123")]
    [InlineData("P12345")]
    [InlineData("X1234")]
    [InlineData("P1A34")]
    [InlineData("P１２３４")]
    [InlineData(" ")]
    [InlineData("P1234\n")]
    public async Task CodigoMalFormado_Devuelve400(string codigo)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(false); s["codigo"] = codigo;
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Obd, s, a.Token));
        Assert.False(await e.LeerAsync(db => db.CodigosOBD.AnyAsync(x => x.Codigo == codigo)));
    }

    [Theory]
    [InlineData("p9234", "P9234")]
    [InlineData("b9234", "B9234")]
    [InlineData("c9234", "C9234")]
    [InlineData("u9234", "U9234")]
    public async Task FormatoDocumentado_NormalizaMayusculas(string codigo, string esperado)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(false); s["codigo"] = codigo;
        using var r = await e.EnviarAsync(HttpMethod.Post, Obd, s, a.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var x = await JsonAsync(r); Assert.Equal(esperado, x.GetProperty("codigo").GetString());
        Assert.NotNull(r.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, await EstadoAsync(HttpMethod.Get, r.Headers.Location!.ToString(), null, a.Token));
    }

    [Theory]
    [InlineData("codigo")]
    [InlineData("descripcion")]
    [InlineData("sistema")]
    [InlineData("causasProbables")]
    [InlineData("gravedad")]
    public async Task CamposObdObligatorios_SeValidanEnAltaYEdicion(string campo)
    {
        var a = await ActorAsync("Administrador"); var x = await NuevoAsync(false, a.Token);
        var s = Datos(false, x); s[campo] = " ";
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, Obd + "/" + Id(x), s, a.Token));
        var alta = Solicitud(false); string codigo = (string)alta["codigo"]!; alta.Remove(campo);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Obd, alta, a.Token));
        if (campo != "codigo") Assert.False(await e.LeerAsync(db => db.CodigosOBD.AnyAsync(v => v.Codigo == codigo)));
        Assert.Equal(1, await TotalLogsAsync(false, Id(x)));
    }

    [Theory]
    [InlineData("Baja")]
    [InlineData("Media")]
    [InlineData("Alta")]
    public async Task GravedadDocumentada_SeConserva(string gravedad)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(false); s["gravedad"] = gravedad;
        using var r = await e.EnviarAsync(HttpMethod.Post, Obd, s, a.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode); Assert.Equal(gravedad, (await JsonAsync(r)).GetProperty("gravedad").GetString());
    }

    [Theory]
    [InlineData("Urgente")]
    [InlineData("alta")]
    [InlineData(null)]
    public async Task GravedadNoDocumentada_Devuelve400(string? gravedad)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(false); s["gravedad"] = gravedad;
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Obd, s, a.Token));
    }

    [Theory]
    [InlineData("nombre")]
    [InlineData("nombreLargo")]
    [InlineData("categoria")]
    [InlineData("precioNegativo")]
    [InlineData("precioAusente")]
    [InlineData("precioGrande")]
    [InlineData("precioPrecision")]
    [InlineData("kmCero")]
    [InlineData("kmNegativo")]
    [InlineData("mesCero")]
    [InlineData("mesNegativo")]
    [InlineData("preventivoSinIntervalo")]
    public async Task ServicioInvalido_NoGuardaAltaNiEdicion(string campo)
    {
        var a = await ActorAsync("Administrador"); var x = await NuevoAsync(true, a.Token);
        void Invalidar(Dictionary<string, object?> s)
        {
            switch (campo)
            {
                case "nombre": s["nombre"] = " "; break;
                case "nombreLargo": s["nombre"] = new string('A',151); break;
                case "categoria": s["categoria"] = "Otro"; break;
                case "precioNegativo": s["precioBase"] = -1; break;
                case "precioAusente": s.Remove("precioBase"); break;
                case "precioGrande": s["precioBase"] = 10000000000m; break;
                case "precioPrecision": s["precioBase"] = 10.001m; break;
                case "kmCero": s["intervaloKm"] = 0; break;
                case "kmNegativo": s["intervaloKm"] = -1; break;
                case "mesCero": s["intervaloMeses"] = 0; break;
                case "mesNegativo": s["intervaloMeses"] = -1; break;
                case "preventivoSinIntervalo": s["intervaloKm"] = null; s["intervaloMeses"] = null; break;
            }
        }
        var alta = Solicitud(true); string nombre = (string)alta["nombre"]!; Invalidar(alta);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Post, Tipos, alta, a.Token));
        var editar = Datos(true, x); Invalidar(editar);
        Assert.Equal(HttpStatusCode.BadRequest, await EstadoAsync(HttpMethod.Put, Tipos + "/" + Id(x), editar, a.Token));
        Igual(true, x, await ObtenerAsync(true, Id(x), a.Token));
        if (campo is not ("nombre" or "nombreLargo")) Assert.False(await e.LeerAsync(db => db.TiposServicio.AnyAsync(v => v.Nombre == nombre)));
    }

    [Theory]
    [InlineData(5000, null)]
    [InlineData(null, 6)]
    [InlineData(5000, 6)]
    public async Task Preventivo_AdmiteUnoOAmbosIntervalos(int? km, int? meses)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(true); s["intervaloKm"] = km; s["intervaloMeses"] = meses;
        using var r = await e.EnviarAsync(HttpMethod.Post, Tipos, s, a.Token); Assert.Equal(HttpStatusCode.Created,r.StatusCode);
        var x = (await r.Content.ReadFromJsonAsync<TipoServicioConsulta>())!;
        Assert.Equal(km,x.IntervaloKm); Assert.Equal(meses,x.IntervaloMeses);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Correctivo_AdmiteSinIntervalosYPrecioCeroOMaximo(int variante)
    {
        var a = await ActorAsync("Administrador"); var s = Solicitud(true);
        decimal precio = variante == 0 ? 0m : 9999999999.99m;
        s["categoria"] = "Correctivo"; s["intervaloKm"] = null; s["intervaloMeses"] = null; s["precioBase"] = precio;
        using var r = await e.EnviarAsync(HttpMethod.Post, Tipos, s, a.Token); Assert.Equal(HttpStatusCode.Created,r.StatusCode);
        Assert.Equal(precio, (await r.Content.ReadFromJsonAsync<TipoServicioConsulta>())!.PrecioBase);
        Assert.NotNull(r.Headers.Location);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DuplicadosInclusoInactivos_NoPermitenAltaNiRenombrarOtro(bool tipo, bool inactivo)
    {
        var a = await ActorAsync("Administrador"); var x = await NuevoAsync(tipo, a.Token); var otro = await NuevoAsync(tipo, a.Token);
        if (inactivo) await BajaAsync(tipo, Id(x), a.Token);
        var s = Solicitud(tipo); s[tipo ? "nombre" : "codigo"] = Clave(tipo,x);
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(HttpMethod.Post,Ruta(tipo),s,a.Token));
        var editar = Datos(tipo,otro); editar[tipo ? "nombre" : "codigo"] = Clave(tipo,x);
        Assert.Equal(HttpStatusCode.Conflict, await EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+Id(otro),editar,a.Token));
        Igual(tipo,otro,await ObtenerAsync(tipo,Id(otro),a.Token));
        Assert.Equal(1, await TotalLogsAsync(tipo,Id(otro)));
    }

    [Theory]
    [InlineData("activo")]
    [InlineData("id")]
    [InlineData("autorId")]
    public async Task NoAceptaCamposControladosPorServidor(string campo)
    {
        var a=await ActorAsync("Administrador");
        foreach(bool tipo in new[]{false,true})
        {
            var x=await NuevoAsync(tipo,a.Token);var s=Datos(tipo,x);s[campo]=campo=="activo"?(object)true:999;
            Assert.Equal(HttpStatusCode.BadRequest,await EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+Id(x),s,a.Token));
            var alta=Solicitud(tipo);alta[campo]=s[campo];
            Assert.Equal(HttpStatusCode.BadRequest,await EstadoAsync(HttpMethod.Post,Ruta(tipo),alta,a.Token));
            Assert.Equal(1,await TotalLogsAsync(tipo,Id(x)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EdicionEInactivacion_RepetidasNoDuplicanYNoReactivan(bool tipo)
    {
        var a=await ActorAsync("Administrador");var x=await NuevoAsync(tipo,a.Token);int id=Id(x);var s=Datos(tipo,x);
        s[tipo?"precioBase":"descripcion"]=tipo?(object)200.25m:"Descripción editada";
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,await EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+id,s,a.Token));
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.NoContent,await BajaAsync(tipo,id,a.Token));
        Assert.Equal(1,await LogsAsync(tipo,id,tipo?"Editar tipo de servicio":"Editar código OBD"));
        Assert.Equal(1,await LogsAsync(tipo,id,tipo?"Inactivar tipo de servicio":"Inactivar código OBD"));
        Assert.Equal(HttpStatusCode.NotFound,await EstadoAsync(HttpMethod.Get,Ruta(tipo)+"/"+id,null,a.Token));
        var lista=await ListaAsync(tipo,"?busqueda="+Uri.EscapeDataString(Clave(tipo,x)),a.Token);
        Assert.Equal(0,lista.GetProperty("totalRegistros").GetInt32());
        using var r=await e.EnviarAsync(HttpMethod.Put,Ruta(tipo)+"/"+id,s,a.Token);
        Assert.Equal(HttpStatusCode.OK,r.StatusCode);Assert.False((await JsonAsync(r)).GetProperty("activo").GetBoolean());
        Assert.Equal(3,await TotalLogsAsync(tipo,id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2147483647)]
    public async Task IdInvalidoOInexistente_DevuelveEstadoEsperado(int id)
    {
        var a=await ActorAsync("Administrador");var esperado=id<=0?HttpStatusCode.BadRequest:HttpStatusCode.NotFound;
        foreach(bool tipo in new[]{false,true})
        {
            Assert.Equal(esperado,await EstadoAsync(HttpMethod.Get,Ruta(tipo)+"/"+id,null,a.Token));
            Assert.Equal(esperado,await EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+id,Solicitud(tipo),a.Token));
            Assert.Equal(esperado,await BajaAsync(tipo,id,a.Token));
        }
    }

    [Theory]
    [InlineData("pagina=0")]
    [InlineData("pagina=-1")]
    [InlineData("tamanoPagina=0")]
    [InlineData("tamanoPagina=101")]
    public async Task PaginacionInvalida_Devuelve400(string query)
    {
        var a=await ActorAsync("Administrador");
        foreach(bool tipo in new[]{false,true})Assert.Equal(HttpStatusCode.BadRequest,await EstadoAsync(HttpMethod.Get,Ruta(tipo)+"?"+query,null,a.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("P")]
    [InlineData(" ")]
    public async Task BusquedaObd_MenosDeDosCaracteres_Devuelve400(string texto)
    {
        var a=await ActorAsync("Administrador");
        Assert.Equal(HttpStatusCode.BadRequest,await EstadoAsync(HttpMethod.Get,Obd+"?busqueda="+Uri.EscapeDataString(texto),null,a.Token));
    }

    [Fact]
    public async Task BusquedaObd_ParcialPorCodigoYDescripcion()
    {
        var a=await ActorAsync("Administrador");var s=Solicitud(false);string etiqueta=Guid.NewGuid().ToString("N");s["descripcion"]="Falla "+etiqueta;
        using var r=await e.EnviarAsync(HttpMethod.Post,Obd,s,a.Token);r.EnsureSuccessStatusCode();var x=await JsonAsync(r);
        var porCodigo=await ListaAsync(false,"?busqueda="+Clave(false,x).ToLowerInvariant(),a.Token);
        var porTexto=await ListaAsync(false,"?busqueda="+etiqueta,a.Token);
        Assert.Equal(Id(x),porCodigo.GetProperty("elementos")[0].GetProperty("id").GetInt32());
        Assert.Equal(Id(x),porTexto.GetProperty("elementos")[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Tipos_BusquedaPaginacionEstableYPaginaGrande()
    {
        var a=await ActorAsync("Administrador");string prefijo="RF13-"+Guid.NewGuid().ToString("N");
        var uno=await NuevoAsync(true,a.Token,prefijo+" A");var dos=await NuevoAsync(true,a.Token,prefijo+" B");
        var p=await ListaAsync(true,"?busqueda="+prefijo+"&pagina=2&tamanoPagina=1",a.Token);
        Assert.Equal(2,p.GetProperty("totalRegistros").GetInt32());Assert.Equal(2,p.GetProperty("totalPaginas").GetInt32());
        Assert.Equal(Id(dos),p.GetProperty("elementos")[0].GetProperty("id").GetInt32());
        var vacia=await ListaAsync(true,"?busqueda="+prefijo+"&pagina=2147483647&tamanoPagina=100",a.Token);
        Assert.Equal(0,vacia.GetProperty("elementos").GetArrayLength());Assert.Equal(2,vacia.GetProperty("totalRegistros").GetInt32());
        var normal=await ListaAsync(true,"?busqueda="+prefijo,a.Token);
        Assert.Equal((1,20),(normal.GetProperty("pagina").GetInt32(),normal.GetProperty("tamanoPagina").GetInt32()));
        Assert.Equal(Id(uno),normal.GetProperty("elementos")[0].GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData(false,"crear")]
    [InlineData(false,"editar")]
    [InlineData(false,"inactivar")]
    [InlineData(true,"crear")]
    [InlineData(true,"editar")]
    [InlineData(true,"inactivar")]
    public async Task FalloSqlTrasBitacora_RevierteYPermiteReintento(bool tipo,string operacion)
    {
        var a=await ActorAsync("Administrador");var x=await NuevoAsync(tipo,a.Token);int id=Id(x);
        var alta=Solicitud(tipo);var editar=Datos(tipo,x);editar[tipo?"precioBase":"descripcion"]=tipo?(object)150m:"Cambio rechazado";
        string accion=(tipo,operacion) switch
        {
            (false,"crear")=>"Crear código OBD",(false,"editar")=>"Editar código OBD",(false,_)=>"Inactivar código OBD",
            (true,"crear")=>"Crear tipo de servicio",(true,"editar")=>"Editar tipo de servicio",_=>"Inactivar tipo de servicio"
        };
        Task<HttpStatusCode> Ejecutar()=>operacion switch
        {
            "crear"=>EstadoAsync(HttpMethod.Post,Ruta(tipo),alta,a.Token),
            "editar"=>EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+id,editar,a.Token),_=>BajaAsync(tipo,id,a.Token)
        };
        e.Fallo.Accion=accion;
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError,await Ejecutar());Assert.True(e.Fallo.BitacoraVisible);
            Assert.False(await e.LeerAsync(db=>db.Bitacoras.AnyAsync(b=>b.Id==e.Fallo.BitacoraId)));
            Igual(tipo,x,await ObtenerAsync(tipo,id,a.Token));
            if(operacion=="crear")
            {
                string clave=(string)alta[tipo?"nombre":"codigo"]!;
                Assert.False(await e.LeerAsync(db=>tipo?db.TiposServicio.AnyAsync(t=>t.Nombre==clave):db.CodigosOBD.AnyAsync(c=>c.Codigo==clave)));
            }
        }
        finally{e.Fallo.Accion=null;}
        Assert.Equal(operacion=="crear"?HttpStatusCode.Created:operacion=="inactivar"?HttpStatusCode.NoContent:HttpStatusCode.OK,await Ejecutar());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AltasConcurrentes_UnaSolaClaveYBitacora(bool tipo)
    {
        var a=await ActorAsync("Administrador");var s=Solicitud(tipo);
        var codigos=await Task.WhenAll(EstadoAsync(HttpMethod.Post,Ruta(tipo),s,a.Token),EstadoAsync(HttpMethod.Post,Ruta(tipo),s,a.Token));
        Assert.Equal(1,codigos.Count(c=>c==HttpStatusCode.Created));Assert.Equal(1,codigos.Count(c=>c==HttpStatusCode.Conflict));
        var p=await ListaAsync(tipo,"?busqueda="+Uri.EscapeDataString((string)s[tipo?"nombre":"codigo"]!),a.Token);
        Assert.Equal(1,p.GetProperty("totalRegistros").GetInt32());Assert.Equal(1,await TotalLogsAsync(tipo,Id(p.GetProperty("elementos")[0])));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EdicionesConcurrentes_NoDuplicanClave(bool tipo)
    {
        var a=await ActorAsync("Administrador");var uno=await NuevoAsync(tipo,a.Token);var dos=await NuevoAsync(tipo,a.Token);
        var s1=Datos(tipo,uno);var s2=Datos(tipo,dos);object clave=Solicitud(tipo)[tipo?"nombre":"codigo"]!;
        s1[tipo?"nombre":"codigo"]=clave;s2[tipo?"nombre":"codigo"]=clave;
        var codigos=await Task.WhenAll(EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+Id(uno),s1,a.Token),EstadoAsync(HttpMethod.Put,Ruta(tipo)+"/"+Id(dos),s2,a.Token));
        Assert.Equal(1,codigos.Count(c=>c==HttpStatusCode.OK));Assert.Equal(1,codigos.Count(c=>c==HttpStatusCode.Conflict));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InactivacionesConcurrentes_UnaSolaBitacora(bool tipo)
    {
        var a=await ActorAsync("Administrador");var x=await NuevoAsync(tipo,a.Token);
        var codigos=await Task.WhenAll(BajaAsync(tipo,Id(x),a.Token),BajaAsync(tipo,Id(x),a.Token));
        Assert.All(codigos,c=>Assert.Equal(HttpStatusCode.NoContent,c));
        Assert.Equal(1,await LogsAsync(tipo,Id(x),tipo?"Inactivar tipo de servicio":"Inactivar código OBD"));
    }

    [Fact]
    public async Task EditarEInactivarCatalogos_ConservaReferenciasYDocumentosHistoricos()
    {
        var a=await ActorAsync("Administrador");var codigo=await NuevoAsync(false,a.Token);var tipo=await NuevoAsync(true,a.Token);
        int vehiculo=await SembrarReferenciasAsync(Id(codigo),Id(tipo),a.Id);string antes=await HistorialAsync(vehiculo);
        var obd=Datos(false,codigo);obd["descripcion"]="Descripción revisada";
        var servicio=Datos(true,tipo);servicio["precioBase"]=999m;servicio["intervaloKm"]=6000;
        Assert.Equal(HttpStatusCode.OK,await EstadoAsync(HttpMethod.Put,Obd+"/"+Id(codigo),obd,a.Token));
        Assert.Equal(HttpStatusCode.OK,await EstadoAsync(HttpMethod.Put,Tipos+"/"+Id(tipo),servicio,a.Token));
        Assert.Equal(HttpStatusCode.NoContent,await BajaAsync(false,Id(codigo),a.Token));
        Assert.Equal(HttpStatusCode.NoContent,await BajaAsync(true,Id(tipo),a.Token));
        Assert.Equal(antes,await HistorialAsync(vehiculo));
        Assert.True(await e.LeerAsync(db=>db.OrdenesCodigosOBD.AnyAsync(x=>x.CodigoObdId==Id(codigo))));
        Assert.True(await e.LeerAsync(db=>db.OrdenesDetalle.AnyAsync(x=>x.TipoServicioId==Id(tipo))));
    }

    private static string Ruta(bool tipo)=>tipo?Tipos:Obd;
    private static int Id(JsonElement x)=>x.GetProperty("id").GetInt32();
    private static string Clave(bool tipo,JsonElement x)=>x.GetProperty(tipo?"nombre":"codigo").GetString()!;
    private static void Igual(bool tipo,JsonElement esperado,JsonElement actual)
    {
        Assert.Equal(Id(esperado),Id(actual));
        Assert.Equal(esperado.GetProperty("activo").GetBoolean(),actual.GetProperty("activo").GetBoolean());
        foreach(string campo in tipo?new[]{"nombre","categoria"}:new[]{"codigo","descripcion","sistema","causasProbables","gravedad"})
            Assert.Equal(esperado.GetProperty(campo).GetString(),actual.GetProperty(campo).GetString());
        if(tipo)
        {
            Assert.Equal(esperado.GetProperty("precioBase").GetDecimal(),actual.GetProperty("precioBase").GetDecimal());
            foreach(string campo in new[]{"intervaloKm","intervaloMeses"})
                Assert.Equal(esperado.GetProperty(campo).GetRawText(),actual.GetProperty(campo).GetRawText());
        }
    }
    private static Dictionary<string,object?> Datos(bool tipo,JsonElement x)
    {
        var s=JsonSerializer.Deserialize<Dictionary<string,object?>>(x.GetRawText())!;s.Remove("id");s.Remove("activo");return s;
    }
    private static Dictionary<string,object?> Solicitud(bool tipo,string? clave=null)=>tipo?new()
    {
        ["nombre"]=clave??"Servicio "+Guid.NewGuid().ToString("N"),["categoria"]="Preventivo",["precioBase"]=100m,["intervaloKm"]=5000,["intervaloMeses"]=null
    }:new()
    {
        ["codigo"]=clave??"B"+Interlocked.Increment(ref _codigo).ToString("D4"),["descripcion"]="Descripción académica",
        ["sistema"]="Sistema de prueba",["causasProbables"]="Causas orientativas de prueba",["gravedad"]="Media"
    };
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r)=>(await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    private async Task<HttpStatusCode> EstadoAsync(HttpMethod metodo,string ruta,object? body=null,string? token=null)
    {
        using var r=await e.EnviarAsync(metodo,ruta,body,token);return r.StatusCode;
    }
    private Task<HttpStatusCode> BajaAsync(bool tipo,int id,string? token)=>EstadoAsync(HttpMethod.Patch,Ruta(tipo)+"/"+id+"/inactivar",null,token);
    private async Task<JsonElement> NuevoAsync(bool tipo,string token,string? clave=null)
    {
        using var r=await e.EnviarAsync(HttpMethod.Post,Ruta(tipo),Solicitud(tipo,clave),token);Assert.Equal(HttpStatusCode.Created,r.StatusCode);return await JsonAsync(r);
    }
    private async Task<JsonElement> ObtenerAsync(bool tipo,int id,string token)
    {
        using var r=await e.EnviarAsync(HttpMethod.Get,Ruta(tipo)+"/"+id,null,token);r.EnsureSuccessStatusCode();return await JsonAsync(r);
    }
    private async Task<JsonElement> ListaAsync(bool tipo,string query,string token)
    {
        using var r=await e.EnviarAsync(HttpMethod.Get,Ruta(tipo)+query,null,token);r.EnsureSuccessStatusCode();return await JsonAsync(r);
    }
    private Task<int> TotalLogsAsync(bool tipo,int id)
    {
        string entidad=tipo?"TipoServicio":"CodigoOBD";
        return e.LeerAsync(db=>db.Bitacoras.CountAsync(b=>b.Entidad==entidad&&b.EntidadId==id));
    }
    private Task<int> LogsAsync(bool tipo,int id,string accion)
    {
        string entidad=tipo?"TipoServicio":"CodigoOBD";
        return e.LeerAsync(db=>db.Bitacoras.CountAsync(b=>b.Entidad==entidad&&b.EntidadId==id&&b.Accion==accion));
    }
    private async Task<(int Id,string Token)> ActorAsync(string rol)
    {
        await e.IniciarAsync();string admin=await e.TokenAsync(EntornoM1Sql.CorreoAdmin,e.Clave);
        if(rol=="Administrador")return(await e.LeerAsync(db=>db.Users.Where(u=>u.Email==EntornoM1Sql.CorreoAdmin).Select(u=>u.Id).SingleAsync()),admin);
        string correo=Guid.NewGuid().ToString("N")+"@pitstop.example";
        using var r=await e.EnviarAsync(HttpMethod.Post,"/api/usuarios",new{nombre="Pruebas catálogos",correo,rol,contrasena=e.Clave},admin);
        r.EnsureSuccessStatusCode();var u=(await r.Content.ReadFromJsonAsync<UsuarioConsulta>())!;
        return(u.Id,await e.TokenAsync(correo,e.Clave));
    }
    private Task<int> SembrarReferenciasAsync(int codigoId,int tipoId,int autorId)=>e.LeerAsync(async db=>
    {
        string marca="K"+Guid.NewGuid().ToString("N")[..18];
        await using var tx=await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.Clientes(Identificacion,Nombre,Telefono,Correo,Activo) VALUES ({marca},'Prueba catálogos','88881111','catalogos@pitstop.example',1);
            DECLARE @cliente int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.Vehiculos(Placa,Marca,Modelo,Anio,Color,Combustible,KilometrajeActual,ClienteId,Activo)
              VALUES ({marca},'Toyota','Echo',2001,'Azul','Gasolina',1000,@cliente,1);
            DECLARE @vehiculo int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesTrabajo(Numero,VehiculoId,ClienteId,CreadaPorId,Estado,KmIngreso,Motivo,FechaCreacion,FechaEntrega)
              VALUES ({marca},@vehiculo,@cliente,{autorId},'Entregada',1000,'Prueba catálogos',SYSUTCDATETIME(),SYSUTCDATETIME());
            DECLARE @orden int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.OrdenesCodigosOBD(OrdenId,CodigoObdId) VALUES (@orden,{codigoId});
            INSERT dbo.OrdenesDetalle(OrdenId,Tipo,TipoServicioId,Descripcion,Cantidad,PrecioUnitario) VALUES (@orden,'Servicio',{tipoId},'Servicio histórico',1,100);
            INSERT dbo.Facturas(Numero,OrdenId,ClienteId,FechaEmision,Subtotal,PorcentajeIva,MontoIva,Total,Estado,EmitidaPorId)
              VALUES ({marca},@orden,@cliente,SYSUTCDATETIME(),100,13,13,113,'Pagada',{autorId});
            DECLARE @factura int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.FacturasDetalle(FacturaId,Descripcion,Cantidad,PrecioUnitario,TotalLinea) VALUES (@factura,'Servicio histórico',1,100,100);
            INSERT dbo.Pagos(FacturaId,Metodo,Monto,FechaPago,RegistradoPorId) VALUES (@factura,'Efectivo',113,SYSUTCDATETIME(),{autorId});
            INSERT dbo.AlertasMantenimiento(VehiculoId,TipoServicioId,Estado,KmVencimiento,FechaCalculo)
              VALUES (@vehiculo,{tipoId},N'Próximo',6000,SYSUTCDATETIME());
            """);
        int id=await db.Vehiculos.Where(v=>v.Placa==marca).Select(v=>v.Id).SingleAsync();await tx.CommitAsync();return id;
    });
    private Task<string> HistorialAsync(int id)=>e.LeerAsync(async db=>JsonSerializer.Serialize(new
    {
        Ordenes=await db.OrdenesTrabajo.AsNoTracking().Where(o=>o.VehiculoId==id).OrderBy(o=>o.Id).ToArrayAsync(),
        Codigos=await db.OrdenesCodigosOBD.AsNoTracking().Where(c=>db.OrdenesTrabajo.Any(o=>o.Id==c.OrdenId&&o.VehiculoId==id)).OrderBy(c=>c.OrdenId).ThenBy(c=>c.CodigoObdId).ToArrayAsync(),
        Detalles=await db.OrdenesDetalle.AsNoTracking().Where(d=>db.OrdenesTrabajo.Any(o=>o.Id==d.OrdenId&&o.VehiculoId==id)).OrderBy(d=>d.Id).ToArrayAsync(),
        Facturas=await db.Facturas.AsNoTracking().Where(f=>db.OrdenesTrabajo.Any(o=>o.Id==f.OrdenId&&o.VehiculoId==id)).OrderBy(f=>f.Id).ToArrayAsync(),
        Lineas=await db.FacturasDetalle.AsNoTracking().Where(d=>db.Facturas.Any(f=>f.Id==d.FacturaId&&db.OrdenesTrabajo.Any(o=>o.Id==f.OrdenId&&o.VehiculoId==id))).OrderBy(d=>d.Id).ToArrayAsync(),
        Pagos=await db.Pagos.AsNoTracking().Where(p=>db.Facturas.Any(f=>f.Id==p.FacturaId&&db.OrdenesTrabajo.Any(o=>o.Id==f.OrdenId&&o.VehiculoId==id))).OrderBy(p=>p.Id).ToArrayAsync(),
        Alertas=await db.AlertasMantenimiento.AsNoTracking().Where(a=>a.VehiculoId==id).OrderBy(a=>a.Id).ToArrayAsync()
    }));
}
