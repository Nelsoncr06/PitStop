using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Construye el panel del personal según su rol y dirige al cliente a su portal.
public sealed class InicioController(PitStopApi api) : Controller
{
    // Carga las consultas de cada panel y reutiliza los resultados del mes para las gráficas.
    [HttpGet("/")]
    public async Task<IActionResult> Index(string? codigo, CancellationToken ct)
    {
        if (User.IsInRole(Roles.Cliente))
            return RedirectToAction("Index", "Portal");

        var ordenes = api.Get<Pagina<Orden>>(Ruta("api/ordenes", ("tamanoPagina", 6)), ct);
        if (User.IsInRole(Roles.Mecanico))
        {
            var catalogo = api.Get<Pagina<Codigo>>(Ruta("api/obd/codigos", ("busqueda", codigo?.Trim()), ("tamanoPagina", 3)), ct);
            await Task.WhenAll(ordenes, catalogo);
            return View(new Panel(await ordenes, 0, 0, null, [], (await catalogo).Elementos, codigo));
        }
        if (!User.IsInRole(Roles.Admin))
            return View(new Panel(await ordenes, 0, 0, null, [], [], null));

        var hoy = Formato.Hoy;
        var inicio = new DateOnly(hoy.Year, hoy.Month, 1);
        var clientes = api.Get<Pagina<JsonElement>>(Ruta("api/clientes", ("tamanoPagina", 1)), ct);
        var vehiculos = api.Get<Pagina<Vehiculo>>(Ruta("api/vehiculos", ("tamanoPagina", 1)), ct);
        var cobros = api.Reporte<Ingreso>("ingresos-pagados", inicio, hoy, ct);
        var estados = api.Reporte<List<PorEstado>>("ordenes", inicio, hoy, ct);
        var meses = Enumerable.Range(-5, 5).Select(async desplazamiento =>
        {
            var primero = inicio.AddMonths(desplazamiento);
            var ultimo = primero.AddMonths(1).AddDays(-1);
            var cifras = await api.Reporte<List<PorEstado>>("ordenes", primero, ultimo, ct);
            return new ActividadMes(primero.ToString("MMM", Formato.CostaRica), cifras.Sum(c => c.Cantidad));
        });
        var anteriores = Task.WhenAll(meses);
        await Task.WhenAll(ordenes, clientes, vehiculos, cobros, estados, anteriores);
        var rutaReportes = Url.Action(nameof(ConsultasController.Reportes), "Consultas",
            new
            {
                fechaDesde = Formato.Iso(inicio),
                fechaHasta = Formato.Iso(hoy)
            });
        return View(new Panel(await ordenes, (await clientes).TotalRegistros, (await vehiculos).TotalRegistros,
            await cobros, await estados, [], null, [.. await anteriores,
                new ActividadMes(hoy.ToString("MMM", Formato.CostaRica), (await estados).Sum(e => e.Cantidad))], rutaReportes));
    }
}
