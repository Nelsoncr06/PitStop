using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Presenta los comprobantes y coordina el cobro, el reenvío y las correcciones autorizadas.
[Route("facturas"), Authorize(Roles = Roles.LecturaFacturas)]
public sealed class FacturasController(PitStopApi api) : ControlTaller(api)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? numero, string? estado, DateOnly? fechaDesde, DateOnly? fechaHasta,
        int pagina = 1, CancellationToken ct = default)
    {
        if (fechaDesde > fechaHasta)
            ModelState.AddModelError("", "La fecha inicial debe ser anterior o igual a la fecha final.");
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(new Pagina<FilaFactura>());
        }

        var path = Ruta("api/facturas", ("numero", numero?.Trim()), ("estado", estado), ("fechaDesde", fechaDesde),
            ("fechaHasta", fechaHasta), ("pagina", Math.Max(1, pagina)), ("tamanoPagina", 16));
        try
        {
            return View(await Api.Get<Pagina<FilaFactura>>(path, ct));
        }
        catch (ErrorApi error) when (error.Status == StatusCodes.Status400BadRequest)
        {
            AnotarErrorFormulario(error);
            return View(new Pagina<FilaFactura>());
        }
    }

    // Añade el estado de la orden para las cuentas autorizadas a entregar el vehículo.
    [HttpGet("{id:int:min(1)}")]
    public async Task<IActionResult> Detalle(int id, CancellationToken ct)
    {
        var factura = await Factura(id, ct);
        var estado = User.EsCaja() ? (await Api.Get<Orden>($"api/ordenes/{factura.Factura.OrdenId}", ct)).Estado : null;
        return View(new VistaFactura(factura, estado));
    }

    // Devuelve al navegador los bytes del comprobante que archiva la API.
    [HttpGet("{id:int:min(1)}/pdf")]
    public async Task<IActionResult> Pdf(int id, CancellationToken ct) =>
        File(await Api.Pdf(id, ct), "application/pdf", $"Factura-{id}.pdf");

    // Usa el total del comprobante consultado y muestra el identificador confirmado por la API.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/pagar"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Pagar(int id, CancellationToken ct)
    {
        var detalle = await Factura(id, ct);
        var f = detalle.Factura;
        // Un POST repetido conserva la decisión de la API sobre el pago original.
        if (HttpMethods.IsGet(Request.Method) && f.Estado != "Pendiente")
            return RedirectToAction(nameof(Detalle), new
            {
                id
            });

        var destinatario = string.IsNullOrWhiteSpace(detalle.Cabecera?.Correo)
            ? "al correo del cliente" : $"a {detalle.Cabecera.Correo}";
        var editor = new Editor("Registrar pago", $"/facturas/{id}", "Confirmar pago total",
            [
                Campo.Elegir("metodo", "Método de pago", "Efectivo", "Tarjeta", "Transferencia"),
                new("referencia", "Referencia", Obligatorio: false, Ayuda: "Obligatoria para tarjeta o transferencia.")
            ])
        {
            Contexto = $"{f.Numero} · Total a cobrar: {Formato.Dinero(f.Total)}. Al confirmar el pago se solicita el envío del PDF {destinatario}.",
            Confirmacion = $"¿Confirmar el pago de {Formato.Dinero(f.Total)} para {f.Numero}?"
        };
        return await Formulario(editor, async body =>
        {
            if (body["metodo"] is "Tarjeta" or "Transferencia" && body["referencia"] is null)
            {
                ModelState.AddModelError("referencia", "Indica la referencia del pago.");
                return View("Editor", editor);
            }
            body["monto"] = f.Total;
            var pago = await Api.Send<PagoConfirmado>(HttpMethod.Post, $"api/facturas/{id}/pagos", body, ct);
            var envio = pago.EnvioCorreoId.HasValue ? $" Envío inicial #{pago.EnvioCorreoId}." : "";
            return Exito($"Pago confirmado. Registro #{pago.Id}." + envio, editor.Volver);
        }, ct);
    }

    // Solicita otro envío del PDF de la factura pagada.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/reenviar"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Reenviar(int id, CancellationToken ct)
    {
        var detalle = await Factura(id, ct);
        var editor = new Editor("Reenviar factura", $"/facturas/{id}", "Solicitar reenvío",
            [new("destino", "Correo de destino alternativo", "email", false,
                Ayuda: "Deja este campo vacío para usar el destinatario de la factura.")])
        {
            Contexto = $"{detalle.Factura.Numero} · {detalle.Cabecera?.Correo}"
        };
        return await Formulario(editor, async body =>
        {
            var envio = await Api.Send<EnvioCreado>(HttpMethod.Post, $"api/facturas/{id}/reenviar", body, ct);
            return Exito($"Reenvío #{envio.EnvioId} solicitado. Consulta el estado en el detalle.", editor.Volver);
        }, ct);
    }

    // Permite a Administración anular o reemitir un comprobante indicando el motivo.
    [AcceptVerbs("GET", "POST"), Route("{id:int:min(1)}/administrar/{accion}"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Administrar(int id, string accion, CancellationToken ct)
    {
        if (accion is not ("anular" or "reemitir"))
            return NotFound();
        var detalle = await Factura(id, ct);
        var anular = accion == "anular";
        var editor = new Editor(anular ? "Anular factura" : "Reemitir factura", $"/facturas/{id}",
            anular ? "Confirmar anulación" : "Confirmar reemisión",
            [new("motivo", "Motivo", "area", Ayuda: "Escribe al menos diez caracteres.")])
        {
            Contexto = detalle.Factura.Numero + (anular ? " quedará anulada." : " será sustituida por un comprobante que reconoce el pago original."),
            Confirmacion = anular ? "¿Anular este comprobante?" : "¿Reemitir este comprobante?"
        };
        return await Formulario(editor, async body =>
        {
            if (body["motivo"]?.ToString()?.Length < 10)
            {
                ModelState.AddModelError("motivo", "Escribe al menos diez caracteres.");
                return View("Editor", editor);
            }
            if (anular)
            {
                await Api.Send(HttpMethod.Patch, $"api/facturas/{id}/anular", body, ct);
                return Exito("La factura quedó anulada.", editor.Volver);
            }
            var nueva = await Api.Send<DetalleFactura>(HttpMethod.Post, $"api/facturas/{id}/reemision", body, ct);
            return Exito("Se reemitió la factura con el pago original.", $"/facturas/{nueva.Factura.Id}");
        }, ct);
    }

    private Task<DetalleFactura> Factura(int id, CancellationToken ct) => Api.Get<DetalleFactura>($"api/facturas/{id}", ct);
}
