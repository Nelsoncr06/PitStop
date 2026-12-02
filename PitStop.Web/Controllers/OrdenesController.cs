using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Coordina el ingreso, el diagnóstico, las líneas de trabajo y las transiciones de una orden.
[Route("ordenes"), Authorize(Roles = Roles.Personal)]
public sealed class OrdenesController(PitStopApi api, Selectores selectores) : ControlTaller(api)
{
    // Mantiene la búsqueda y corrige el enlace si la página solicitada supera la última.
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] FiltroOrdenes filtro, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(new ListaOrdenes(filtro));
        }

        filtro.Placa = filtro.Placa?.Trim();
        filtro.Estado = filtro.Estado?.Trim();
        var lista = await Api.Get<Pagina<Orden>>(Ruta("api/ordenes",
            ("placa", filtro.Placa), ("estado", filtro.Estado), ("fechaDesde", filtro.FechaDesde),
            ("fechaHasta", filtro.FechaHasta), ("pagina", filtro.Pagina), ("tamanoPagina", 16)), ct);

        if (filtro.Pagina > lista.Ultima)
            return RedirectToAction(nameof(Index), ParametrosListado(filtro, lista.Ultima));

        var rutaLista = Url.Action(nameof(Index), ParametrosListado(filtro, lista.PaginaActual));
        return View(new ListaOrdenes(filtro, lista, rutaLista));
    }

    // Carga la orden y conserva la ruta de regreso a los filtros autorizados.
    [HttpGet("{id:int:min(1)}")]
    public async Task<IActionResult> Detalle(int id, [FromQuery] string? volver, CancellationToken ct)
    {
        var orden = await Orden(id, ct);
        var vehiculo = Api.VehiculoVisible(orden.VehiculoId, ct);
        var factura = FacturaVigente(orden, ct);
        await Task.WhenAll(vehiculo, factura);

        var rutaLista = Url.Action(nameof(Index));
        if (rutaLista is not null && volver is not null && Url.IsLocalUrl(volver) &&
            volver.StartsWith(rutaLista + "?", StringComparison.Ordinal))
            rutaLista = volver;

        return View(new VistaOrden(orden, await factura, await vehiculo, rutaLista));
    }

    private static object ParametrosListado(FiltroOrdenes filtro, int pagina) => new
    {
        placa = filtro.Placa,
        estado = filtro.Estado,
        fechaDesde = filtro.FechaDesde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        fechaHasta = filtro.FechaHasta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        pagina = pagina == 1 ? (int?)null : pagina
    };

    private async Task<DetalleFactura?> FacturaVigente(Orden orden, CancellationToken ct)
    {
        if (!User.EsCaja() || orden.Estado is not (Estados.Lista or Estados.Entregada))
            return null;

        // La API filtra facturas por cliente histórico. Localizamos la vigente de esta orden.
        for (var p = 1; ; p++)
        {
            var pagina = await Api.Get<Pagina<FilaFactura>>(Ruta("api/facturas", ("clienteId", orden.ClienteId),
                ("pagina", p), ("tamanoPagina", 100)), ct);
            var fila = pagina.Elementos.FirstOrDefault(f => f.OrdenId == orden.Id && f.Estado != "Anulada");
            if (fila is not null)
                return await Api.Get<DetalleFactura>($"api/facturas/{fila.Id}", ct);
            if (pagina.Elementos.Count == 0 || p >= pagina.Ultima)
                return null;
        }
    }

    // Guía la selección del cliente activo y de uno de sus vehículos.
    [HttpGet("nueva"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Nueva(int? clienteId, int? vehiculoId, string? buscar,
        int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid || clienteId is <= 0 || vehiculoId is <= 0)
            throw new ErrorApi(400, "La selección del cliente, el vehículo o la página no es válida.");

        if (vehiculoId is int id)
        {
            var datos = await CargarIngreso(id, new IngresoOrdenForm { ClienteId = clienteId, VehiculoId = id }, buscar, ct);
            if (!datos.VehiculoDisponible)
                Response.StatusCode = StatusCodes.Status409Conflict;

            datos.Formulario.KmIngreso = datos.Vehiculo!.KilometrajeActual;
            return View(datos);
        }

        if (clienteId is int propietario)
        {
            var cliente = await Api.Get<ClienteIngreso>($"api/clientes/{propietario}", ct);
            if (!cliente.Activo)
                throw new ErrorApi(409, "Selecciona un cliente activo para abrir una orden.");

            var vehiculos = await Api.Get<Pagina<Vehiculo>>(Ruta("api/vehiculos", ("clienteId", propietario),
                ("activo", true), ("pagina", Math.Max(1, pagina)), ("tamanoPagina", 12)), ct);
            if (pagina > vehiculos.Ultima)
                return RedirectToAction(nameof(Nueva), new
                {
                    clienteId = propietario,
                    buscar,
                    pagina = vehiculos.Ultima
                });

            return View(new VistaIngresoOrden { Buscar = buscar, Cliente = cliente, Vehiculos = vehiculos });
        }

        buscar = buscar?.Trim();
        var clientes = await Api.Get<Pagina<ClienteIngreso>>(Ruta("api/clientes", ("buscar", buscar),
            ("activo", true), ("pagina", Math.Max(1, pagina)), ("tamanoPagina", 12)), ct);
        if (pagina > clientes.Ultima)
            return RedirectToAction(nameof(Nueva), new
            {
                buscar,
                pagina = clientes.Ultima
            });

        return View(new VistaIngresoOrden { Buscar = buscar, Clientes = clientes });
    }

    // Vuelve a comprobar la titularidad y el kilometraje al registrar el ingreso.
    [HttpPost("nueva"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Nueva([FromForm] IngresoOrdenForm formulario, [FromForm] string? buscar, CancellationToken ct)
    {
        if (formulario.VehiculoId is not int vehiculoId || vehiculoId <= 0)
            throw new ErrorApi(400, "Selecciona un vehículo para abrir la orden.");

        var datos = await CargarIngreso(vehiculoId, formulario, buscar, ct);
        if (!datos.VehiculoDisponible)
        {
            Response.StatusCode = StatusCodes.Status409Conflict;
            return View(datos);
        }

        if (formulario.KmIngreso is >= 0 && formulario.KmIngreso < datos.Vehiculo!.KilometrajeActual)
            ModelState.AddModelError("Formulario.KmIngreso", "El kilometraje de ingreso debe ser al menos el último registrado para este vehículo.");
        if (formulario.MecanicoId is > 0 && datos.Mecanicos.All(m => m.Id != formulario.MecanicoId))
            ModelState.AddModelError("Formulario.MecanicoId", "Selecciona un mecánico disponible.");

        if (ModelState.IsValid)
        {
            try
            {
                var orden = await Api.Send<Orden>(HttpMethod.Post, "api/ordenes", formulario, ct);
                return Exito($"Se creó la orden {orden.Numero}.", $"/ordenes/{orden.Id}");
            }
            catch (ErrorApi error) when (error.DeFormulario)
            {
                AnotarErrorFormulario(error);
            }
        }
        else
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
        return View(datos);
    }

    // Recupera la ficha vigente para detectar cambios ocurridos mientras el formulario estaba abierto.
    private async Task<VistaIngresoOrden> CargarIngreso(int id, IngresoOrdenForm formulario, string? buscar, CancellationToken ct)
    {
        var vehiculo = await Api.Get<Vehiculo>($"api/vehiculos/{id}", ct);
        var cliente = await Api.Get<ClienteIngreso>($"api/clientes/{formulario.ClienteId ?? vehiculo.ClienteId}", ct);
        formulario.ClienteId ??= cliente.Id;
        var disponible = cliente.Activo && vehiculo.Activo && vehiculo.ClienteId == cliente.Id;
        return new VistaIngresoOrden
        {
            Buscar = buscar,
            Cliente = cliente,
            Vehiculo = vehiculo,
            Formulario = formulario,
            VehiculoDisponible = disponible,
            Mecanicos = disponible ? await Api.Get<List<Mecanico>>("api/mecanicos", ct) : []
        };
    }

    // Ofrece los mecánicos disponibles y conserva al que ya está asociado.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/asignar"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Asignar(int id, CancellationToken ct)
    {
        var orden = await Orden(id, ct);
        var campo = await selectores.Referencia("mecanicoId", "Mecánico", "mecanicos", true, ct, orden.MecanicoId?.ToString());
        var editor = DeOrden(orden, "Asignar mecánico", "Guardar asignación", [campo]);
        editor.Valores["mecanicoId"] = orden.MecanicoId?.ToString();
        return await Modificar(id, "mecanico", HttpMethod.Patch, editor, ct);
    }

    // Relaciona el paso elegido con la transición del taller y comprueba el rol que la solicita.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/estado/{paso}")]
    public async Task<IActionResult> Estado(int id, string paso, CancellationToken ct)
    {
        var estado = paso switch
        {
            "diagnostico" => Estados.Diagnostico,
            "reparacion" => Estados.Reparacion,
            "lista" => Estados.Lista,
            "entregar" => Estados.Entregada,
            "cancelar" => Estados.Cancelada,
            _ => null
        };
        if (estado is null)
            return NotFound();
        var permitido = estado is Estados.Entregada or Estados.Cancelada ? User.EsCaja() : User.EsTecnico();
        if (!permitido)
            return Forbid();
        var orden = await Orden(id, ct);
        var cancelar = estado == Estados.Cancelada;
        var editor = DeOrden(orden, cancelar ? "Cancelar orden" : "Cambiar estado", cancelar ? "Confirmar cancelación" : "Confirmar cambio",
            cancelar ? [new("motivoCancelacion", "Motivo de cancelación", "area")] : []);
        editor.Contexto = $"{orden.Numero} · {orden.Placa}. Estado actual: {orden.Estado}. Nuevo estado: {estado}.";
        return await Formulario(editor, async body =>
        {
            body["estado"] = estado;
            await Api.Send(HttpMethod.Patch, $"api/ordenes/{id}/estado", body, ct);
            return Exito($"La orden pasó a «{estado}».", editor.Volver);
        }, ct);
    }

    // Carga las observaciones registradas y los códigos disponibles.
    [HttpGet("{id:int:min(1)}/diagnostico"), Authorize(Roles = Roles.Tecnicos)]
    public async Task<IActionResult> Diagnostico(int id, CancellationToken ct)
    {
        var orden = await OrdenEnTrabajo(id, ct);
        var formulario = new DiagnosticoOrdenForm { Observaciones = orden.ObservacionesDiagnostico };
        return View(await CargarDiagnostico(orden, formulario, ct));
    }

    // Guarda la observación y los nuevos vínculos OBD-II de la orden.
    [HttpPost("{id:int:min(1)}/diagnostico"), Authorize(Roles = Roles.Tecnicos)]
    public async Task<IActionResult> Diagnostico(int id, [FromForm] DiagnosticoOrdenForm formulario, CancellationToken ct)
    {
        var orden = await OrdenEnTrabajo(id, ct);
        if (ModelState.IsValid)
        {
            try
            {
                // La API añade los nuevos vínculos y conserva los códigos registrados previamente.
                await Api.Send(HttpMethod.Put, $"api/ordenes/{id}/diagnostico", formulario, ct);
                return Exito("El diagnóstico se guardó.", $"/ordenes/{id}");
            }
            catch (ErrorApi error) when (error.DeFormulario)
            {
                AnotarErrorFormulario(error);
            }
        }
        else
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
        return View(await CargarDiagnostico(orden, formulario, ct));
    }

    // Excluye del selector los códigos inactivos y los que ya están asociados.
    private async Task<VistaDiagnostico> CargarDiagnostico(Orden orden, DiagnosticoOrdenForm formulario, CancellationToken ct)
    {
        var catalogo = await Api.Paginas<Codigo>(p => Ruta("api/obd/codigos", ("pagina", p), ("tamanoPagina", 100)), ct);
        var asociados = orden.CodigosObd.Select(codigo => codigo.Id).ToHashSet();
        var disponibles = catalogo.Where(codigo => codigo.Activo && !asociados.Contains(codigo.Id)).ToList();
        return new VistaDiagnostico(orden, formulario, disponibles);
    }

    // Utiliza el mismo editor para agregar o actualizar un servicio o repuesto.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/lineas/nueva"),
     Route("{id:int:min(1)}/lineas/{lineaId:int:min(1)}/editar"), Authorize(Roles = Roles.Tecnicos)]
    public async Task<IActionResult> EditarLinea(int id, [FromRoute] int? lineaId, CancellationToken ct)
    {
        var orden = await OrdenEnTrabajo(id, ct);
        var linea = lineaId.HasValue ? orden.Detalles.FirstOrDefault(l => l.Id == lineaId) : null;
        if (lineaId.HasValue && linea is null)
            return NotFound();
        var tipo = await selectores.Referencia("tipoServicioId", "Tipo de servicio", "servicios", false, ct, linea?.TipoServicioId?.ToString());
        var editor = DeOrden(orden, linea is null ? "Agregar línea" : "Editar línea", "Guardar línea",
            [
                Campo.Elegir("tipo", "Tipo de línea", "Servicio", "Repuesto"),
                tipo,
                new("descripcion", "Descripción"),
                new("cantidad", "Cantidad", "importe", Min: "0.01", Max: "9999999999.99"),
                new("precioUnitario", "Precio unitario (₡)", "importe", Min: "0", Max: "9999999999.99")
            ]);
        if (linea is not null)
            editor.Cargar(JsonSerializer.SerializeToElement(linea, PitStopApi.Json));
        else
        {
            editor.Valores["tipo"] = "Servicio";
            editor.Valores["cantidad"] = "1";
        }
        return await Modificar(id, lineaId.HasValue ? $"detalles/{lineaId}" : "detalles",
            lineaId.HasValue ? HttpMethod.Put : HttpMethod.Post, editor, ct);
    }

    // Solicita la emisión y abre el comprobante con el identificador devuelto.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/facturar"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Facturar(int id, CancellationToken ct)
    {
        var orden = await Orden(id, ct);
        var editor = DeOrden(orden, "Emitir factura", "Emitir factura", []);
        editor.Contexto = $"{orden.Numero} · {orden.ClienteNombre}. Subtotal de las líneas: {Formato.Dinero(orden.Subtotal)}.";
        return await Formulario(editor, async _ =>
        {
            var factura = await Api.Send<IdCreado>(HttpMethod.Post, $"api/ordenes/{id}/factura", null, ct);
            return Exito("Se emitió la factura.", $"/facturas/{factura.Id}");
        }, ct);
    }

    private Task<Orden> Orden(int id, CancellationToken ct) => Api.Get<Orden>($"api/ordenes/{id}", ct);

    // Verifica que el estado permita editar el diagnóstico o las líneas de la orden.
    private async Task<Orden> OrdenEnTrabajo(int id, CancellationToken ct)
    {
        var orden = await Orden(id, ct);
        if (!Estados.EnTrabajo(orden.Estado))
            throw new ErrorApi(409, "El diagnóstico y las líneas se editan mientras la orden está en diagnóstico o reparación.");
        return orden;
    }
    private static Editor DeOrden(Orden orden, string titulo, string boton, List<Campo> campos) =>
        new(titulo, $"/ordenes/{orden.Id}", boton, campos)
        {
            Contexto = $"{orden.Numero} · {orden.Placa} · {orden.ClienteNombre}"
        };

    private Task<IActionResult> Modificar(int id, string ruta, HttpMethod metodo, Editor editor, CancellationToken ct) =>
        Formulario(editor, async body =>
        {
            await Api.Send(metodo, $"api/ordenes/{id}/{ruta}", body, ct);
            return Exito("Se guardaron los cambios en la orden.", editor.Volver);
        }, ct);
}
