using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Atiende el historial, el mantenimiento, los reportes y la configuración con los permisos de cada acción.
public sealed class ConsultasController(PitStopApi api) : ControlTaller(api)
{
    // Consulta los servicios entregados aun cuando la ficha actual del vehículo corresponde a otro titular.
    [HttpGet("vehiculos/{id:int:min(1)}/historial")]
    public async Task<IActionResult> Historial(int id, DateOnly? fechaDesde, DateOnly? fechaHasta,
        int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(new Historial(null, new()));
        }

        var vehiculo = Api.VehiculoVisible(id, ct);
        var historial = Api.Get<Pagina<Orden>>(Ruta($"api/vehiculos/{id}/historial", ("fechaDesde", fechaDesde),
            ("fechaHasta", fechaHasta), ("pagina", Math.Max(1, pagina)), ("tamanoPagina", 12)), ct);
        try
        {
            await Task.WhenAll(vehiculo, historial);
            return View(new Historial(await vehiculo, await historial));
        }
        catch (ErrorApi error) when (error.Status == StatusCodes.Status400BadRequest)
        {
            AnotarErrorFormulario(error);
            return View(new Historial(await vehiculo, new()));
        }
    }

    [HttpGet("alertas"), Authorize(Roles = Roles.Personal)]
    public async Task<IActionResult> Alertas(int? vehiculoId, string? estado, CancellationToken ct)
    {
        if (!ModelState.IsValid || vehiculoId is <= 0)
        {
            if (vehiculoId is <= 0)
                ModelState.AddModelError(nameof(vehiculoId), "Indica un identificador de vehículo mayor a cero.");
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(Array.Empty<Alerta>());
        }

        var alertas = await Api.Get<List<Alerta>>(Ruta("api/alertas", ("vehiculoId", vehiculoId), ("estado", estado)), ct);
        return View(alertas);
    }

    // Consulta los cinco reportes con el mismo intervalo. La primera visita usa el mes actual del taller.
    [HttpGet("reportes"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Reportes(DateOnly? fechaDesde, DateOnly? fechaHasta, CancellationToken ct)
    {
        if (!Request.Query.ContainsKey(nameof(fechaDesde)) && !Request.Query.ContainsKey(nameof(fechaHasta)))
        {
            var hoy = Formato.Hoy;
            fechaDesde = new DateOnly(hoy.Year, hoy.Month, 1);
            fechaHasta = hoy;
        }

        var vacio = new Reportes(fechaDesde, fechaHasta, [], [], new(0, 0), new(0, 0), []);
        if (!ModelState.IsValid || fechaDesde is not DateOnly desde || fechaHasta is not DateOnly hasta)
        {
            if (ModelState.IsValid)
                ModelState.AddModelError("", "Selecciona la fecha inicial y la fecha final.");
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(vacio);
        }

        try
        {
            var estados = Api.Reporte<List<PorEstado>>("ordenes", desde, hasta, ct);
            var trabajos = Api.Reporte<List<Reparacion>>("reparaciones", desde, hasta, ct);
            var facturado = Api.Reporte<Ingreso>("ingresos-facturados", desde, hasta, ct);
            var pagado = Api.Reporte<Ingreso>("ingresos-pagados", desde, hasta, ct);
            var pendientes = Api.Reporte<List<Pendiente>>("facturas-pendientes", desde, hasta, ct);
            await Task.WhenAll(estados, trabajos, facturado, pagado, pendientes);
            return View(new Reportes(desde, hasta, await estados, await trabajos, await facturado, await pagado, await pendientes));
        }
        catch (ErrorApi error) when (error.Status == 400)
        {
            AnotarErrorFormulario(error);
            return View(vacio);
        }
    }

    // Compara la versión que recibió el formulario y envía los cambios de configuración permitidos.
    [AcceptVerbs("GET", "POST"), Route("configuracion"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Configuracion(CancellationToken ct)
    {
        var config = await Api.Get<JsonElement>("api/configuracion", ct);
        var editor = new Editor("Configuración del taller", "/", "Guardar configuración",
            [
                new("datosTaller", "Datos del taller", "area", false),
                new("ivaPorcentaje", "IVA (%)", "importe", Min: "0", Max: "100"),
                new("umbralKm", "Aviso previo en kilómetros", "entero", Min: "0"),
                new("umbralDias", "Aviso previo en días", "entero", Min: "0"),
                new("host", "Servidor SMTP", Obligatorio: false),
                new("puerto", "Puerto SMTP", "entero", false, "1", "65535"),
                new("remitente", "Correo del remitente", "email", false)
            ]);
        editor.Cargar(config);
        if (config.TryGetProperty("smtp", out var smtp) && smtp.ValueKind == JsonValueKind.Object)
            editor.Cargar(smtp);

        editor.Version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.GetRawText())));
        if (HttpMethods.IsPost(Request.Method) && (await Request.ReadFormAsync(ct))["version"] != editor.Version)
        {
            ModelState.AddModelError("", "La configuración cambió. Revisa los valores actuales antes de guardar.");
            Response.StatusCode = 409;
            return View("Editor", editor);
        }
        return await Formulario(editor, async body =>
        {
            // PATCH solo envía los ajustes que el operador efectivamente cambió.
            var cambios = new Dictionary<string, object?>();
            if (body["datosTaller"] is null && config.TryGetProperty("datosTaller", out var datos) &&
                datos.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(datos.GetString()))
            {
                ModelState.AddModelError("datosTaller", "Los datos del taller deben conservar un valor.");
                return View("Editor", editor);
            }
            foreach (var clave in new[] { "datosTaller", "ivaPorcentaje", "umbralKm", "umbralDias" })
            {
                var actual = config.TryGetProperty(clave, out var original) ? original : default;
                if (body[clave] is not null && !JsonElement.DeepEquals(actual, JsonSerializer.SerializeToElement(body[clave])))
                    cambios[clave] = body[clave];
            }
            var nuevoSmtp = new
            {
                host = body["host"],
                puerto = body["puerto"],
                remitente = body["remitente"]
            };
            if (smtp.ValueKind == JsonValueKind.Object || body["host"] is not null || body["puerto"] is not null || body["remitente"] is not null)
            {
                if (body["host"] is null || body["puerto"] is null || body["remitente"] is null)
                {
                    ModelState.AddModelError("", "Completa servidor, puerto y remitente para cambiar el SMTP.");
                    return View("Editor", editor);
                }
                if (smtp.ValueKind != JsonValueKind.Object || !JsonElement.DeepEquals(smtp, JsonSerializer.SerializeToElement(nuevoSmtp)))
                    cambios["smtp"] = nuevoSmtp;
            }
            if (cambios.Count == 0)
                return Exito("La configuración ya contiene esos valores.", "/configuracion");
            await Api.Send(HttpMethod.Patch, "api/configuracion", cambios, ct);
            return Exito("Configuración guardada.", "/configuracion");
        }, ct);
    }
}
