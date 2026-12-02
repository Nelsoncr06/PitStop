using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Consulta vehículos, servicios y facturas usando la sesión del cliente titular.
[Route("portal"), Authorize(Roles = Roles.Cliente)]
public sealed class PortalController(PitStopApi api) : Controller
{
    // Cruza las órdenes autorizadas con las facturas para presentar los datos del vehículo seleccionado.
    [HttpGet("")]
    public async Task<IActionResult> Index(int? vehiculoId, int historial = 1, int facturas = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || vehiculoId is <= 0)
            throw new ErrorApi(400, "Selecciona un vehículo y una página válidos.");

        var vehiculos = await api.Paginas<Vehiculo>(p => Ruta("api/vehiculos", ("pagina", p), ("tamanoPagina", 100)), ct);
        var seleccion = vehiculoId.HasValue ? vehiculos.FirstOrDefault(v => v.Id == vehiculoId) :
            vehiculos.FirstOrDefault(v => v.Activo) ?? vehiculos.FirstOrDefault();
        if (vehiculoId.HasValue && seleccion is null)
            throw new ErrorApi(404, "El vehículo no está disponible en tu portal.");
        if (seleccion is null)
            return View(new PortalCliente(vehiculos, null, null, new(), [], new()));

        var ordenes = api.Paginas<Orden>(p => OrdenesDePlaca(seleccion.Placa, p), ct);
        var servicios = api.Get<Pagina<Orden>>(Ruta($"api/vehiculos/{seleccion.Id}/historial",
            ("pagina", Math.Max(1, historial)), ("tamanoPagina", 5)), ct);
        var alertas = api.Get<List<Alerta>>(Ruta("api/alertas", ("vehiculoId", seleccion.Id)), ct);
        var comprobantes = api.Paginas<FilaFactura>(p => Ruta("api/facturas", ("pagina", p), ("tamanoPagina", 100)), ct);
        await Task.WhenAll(ordenes, servicios, alertas, comprobantes);

        // La API ya aplicó la titularidad del usuario. La placa es un filtro parcial, así que cruzamos IDs.
        var propias = (await ordenes).Where(o => o.VehiculoId == seleccion.Id).ToList();
        var ids = propias.Select(o => o.Id).ToHashSet();
        var delVehiculo = (await comprobantes).Where(f => ids.Contains(f.OrdenId)).ToList();
        var pagina = Math.Clamp(facturas, 1, Math.Max(1, (delVehiculo.Count + 4) / 5));
        var facturasPagina = new Pagina<FilaFactura>
        {
            Elementos = delVehiculo.Skip((pagina - 1) * 5).Take(5).ToList(),
            TotalRegistros = delVehiculo.Count,
            PaginaApi = pagina,
            TamanoPagina = 5
        };
        return View(new PortalCliente(vehiculos, seleccion, propias.FirstOrDefault(), await servicios,
            (await alertas).Where(a => a.Estado != "Cerrada").ToList(), facturasPagina));
    }

    // Ofrece un acceso por placa a los servicios entregados a esta cuenta.
    [HttpGet("historial")]
    public async Task<IActionResult> Historial(CancellationToken ct)
    {
        // La API lista las órdenes del cliente que recibió el servicio, incluso tras una transferencia.
        var ordenes = await api.Paginas<Orden>(p => Ruta("api/ordenes", ("estado", Estados.Entregada),
            ("pagina", p), ("tamanoPagina", 100)), ct);
        var vehiculos = ordenes.Where(o => o.FechaEntrega.HasValue)
            .DistinctBy(o => o.VehiculoId)
            .OrderBy(o => o.Placa, StringComparer.OrdinalIgnoreCase)
            .Select(o => new VehiculoConHistorial(o.VehiculoId, o.Placa))
            .ToList();
        return View(vehiculos);
    }

    [HttpGet("ordenes/{id:int:min(1)}")]
    public async Task<IActionResult> Orden(int id, CancellationToken ct)
    {
        var orden = await api.Get<Orden>($"api/ordenes/{id}", ct);
        var vehiculo = await api.VehiculoVisible(orden.VehiculoId, ct);
        return View("~/Views/Ordenes/Detalle.cshtml", new VistaOrden(orden, null, vehiculo));
    }

    // Devuelve el fragmento de la orden más reciente durante las consultas automáticas.
    [HttpGet("progreso"), SinRenovacion]
    public async Task<IActionResult> Progreso(int vehiculoId, CancellationToken ct)
    {
        if (!ModelState.IsValid || vehiculoId <= 0)
            return BadRequest();

        var vehiculo = await api.Get<Vehiculo>($"api/vehiculos/{vehiculoId}", ct);
        for (var p = 1; ; p++)
        {
            var pagina = await api.Get<Pagina<Orden>>(OrdenesDePlaca(vehiculo.Placa, p), ct);
            var orden = pagina.Elementos.FirstOrDefault(o => o.VehiculoId == vehiculo.Id);
            if (orden is not null || pagina.Elementos.Count == 0 || p >= pagina.Ultima)
                return PartialView("_Progreso", orden);
        }
    }

    private static string OrdenesDePlaca(string placa, int pagina) =>
        Ruta("api/ordenes", ("placa", placa), ("pagina", pagina), ("tamanoPagina", 100));
}
