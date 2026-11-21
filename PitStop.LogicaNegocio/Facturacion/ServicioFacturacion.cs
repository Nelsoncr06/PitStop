using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net.Mail;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.Entidades.Modelos;

// Aplica las reglas de emisión y cobro de facturas y coordina las demás operaciones de facturación.
// se comunica con los repositorios de facturación, órdenes, clientes y configuración del taller para obtener y persistir los datos necesarios.
namespace PitStop.LogicaNegocio.Facturacion;

public sealed class ServicioFacturacion(
    FacturasRepositorio facturas,
    IOrdenesRepositorio ordenes,
    IClientesConsultaRepositorio clientes,
    IConfiguracionTallerRepositorio configuracion,
    TimeProvider reloj)
{
    public Task<FacturaEmitida> EmitirAsync(int ordenId, int autorId, CancellationToken ct)
    {
        if (ordenId <= 0)
            throw new ErrorAdministracion(
                MotivoAdministracion.DatosInvalidos,
                "El identificador de la orden debe ser positivo.");

        return facturas.EnTransaccionAsync(autorId, async rol =>
        {
            var orden = await ordenes.ObtenerAsync(ordenId, autorId, rol, ct)
                ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "La orden no existe.");

            // Solo se factura una orden lista para entrega, con al menos una línea y sin factura vigente.
            if (orden.Estado != ReglasOrdenes.ListaParaEntrega || orden.Detalles.Count == 0)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "La orden debe estar lista para entrega y tener al menos una línea.");

            if (await facturas.TieneVigenteAsync(ordenId, ct))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "La orden ya tiene una factura vigente.");

            // Exige que el correo registrado sea una dirección válida por sí sola y sin saltos de línea.
            var cliente = await clientes.ObtenerAsync(orden.ClienteId, autorId, rol, ct);
            if (cliente is null || !MailAddress.TryCreate(cliente.Correo, out var correo)
                || correo.Address != cliente.Correo || cliente.Correo.IndexOfAny(['\r', '\n']) >= 0)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Corrige el correo del cliente de la orden antes de emitir.");

            // Conserva en la cabecera los datos del taller, la orden y el cliente al momento de emitir.
            var parametros = await configuracion.ConsultarAsync(ct);
            var cabecera = new CabeceraEmision(
                parametros.DatosTaller,
                orden.Numero,
                orden.Placa,
                orden.KmIngreso,
                cliente.Identificacion,
                cliente.Nombre,
                cliente.Correo,
                cliente.Telefono,
                cliente.Direccion);

            // TotalLinea y Subtotal proceden de M3. Incluso una orden antigua debe caber en DECIMAL(12,2).
            decimal subtotal = orden.Subtotal;
            if (subtotal > ReglasOrdenes.MaximoDecimal)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "El subtotal excede la capacidad de la factura.");

            // Aplica el IVA configurado, redondea el impuesto y comprueba que el total pueda almacenarse.
            decimal iva = decimal.Round(subtotal * parametros.IvaPorcentaje / 100m, 2, MidpointRounding.AwayFromZero);
            decimal total = subtotal + iva;
            if (total > ReglasOrdenes.MaximoDecimal)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "El total con IVA excede la capacidad de la factura.");

            var factura = new Factura
            {
                Numero = await facturas.SiguienteNumeroAsync(ct),
                OrdenId = orden.Id,
                ClienteId = cliente.Id,
                FechaEmision = reloj.GetUtcNow().UtcDateTime,
                Estado = "Pendiente",
                EmitidaPorId = autorId,
                Subtotal = subtotal,
                PorcentajeIva = parametros.IvaPorcentaje,
                MontoIva = iva,
                Total = total
            };

            // Copia las líneas de la orden para conservar lo facturado al momento de la emisión.
            var lineas = orden.Detalles.Select(l =>
                new LineaFacturaEmitida(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.TotalLinea)).ToArray();

            await facturas.GuardarEmisionAsync(factura, cabecera, lineas, ct);

            return new FacturaEmitida(
                factura.Id,
                factura.Numero,
                factura.OrdenId,
                factura.ClienteId,
                factura.FechaEmision,
                factura.Estado,
                cabecera,
                lineas,
                subtotal,
                factura.PorcentajeIva,
                iva,
                total);
        }, ct);
    }

    public Task<PagoRegistrado> RegistrarPagoAsync(
        int facturaId,
        RegistrarPagoSolicitud solicitud,
        int autorId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (facturaId <= 0)
            throw new ErrorAdministracion(
                MotivoAdministracion.DatosInvalidos,
                "El identificador de la factura debe ser positivo.");

        // Quita los espacios de los extremos y convierte una referencia en blanco a null antes de validar.
        var normalizada = new RegistrarPagoSolicitud
        {
            Metodo = solicitud.Metodo?.Trim() ?? string.Empty,
            Monto = solicitud.Monto,
            Referencia = string.IsNullOrWhiteSpace(solicitud.Referencia) ? null : solicitud.Referencia.Trim()
        };

        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(normalizada, new ValidationContext(normalizada), errores, true))
            throw new ErrorAdministracion(
                MotivoAdministracion.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));

        return facturas.EnTransaccionAsync(autorId, async rol =>
        {
            var factura = await facturas.CargarParaPagoAsync(facturaId, ct)
                ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "La factura no existe.");

            if (factura.Estado == "Anulada")
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Una factura anulada no admite pagos.");

            // Si la reemisión ya reconoce el pago original, bloquea el registro de otro pago.
            if (factura.PagoReconocidoId.HasValue)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "El pago original ya está reconocido en la reemisión.");

            // Un reintento recupera el pago registrado solo si la factura está pagada y los datos coinciden.
            var pago = await facturas.ObtenerPagoAsync(facturaId, ct);
            if (pago is not null)
            {
                if (factura.Estado != "Pagada" || pago.Metodo != normalizada.Metodo
                    || pago.Monto != normalizada.Monto || pago.Referencia != normalizada.Referencia)
                    throw new ErrorAdministracion(
                        MotivoAdministracion.Conflicto,
                        "La factura ya tiene un pago con otros datos o presenta un estado incompatible.");

                // También permite recuperar la respuesta después de la entrega, sin volver a cobrar.
                return await facturas.ConsultarPagoAsync(factura, ct);
            }

            if (factura.Estado != "Pendiente")
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "La factura debe estar pendiente para registrar su pago.");

            if (normalizada.Monto != factura.Total)
                throw new ErrorAdministracion(
                    MotivoAdministracion.DatosInvalidos,
                    "El monto debe coincidir exactamente con el total de la factura.");

            // Si otra factura de la misma orden conserva un pago, exige conciliarlo antes de un nuevo cobro.
            if (await facturas.TienePagoAnteriorAsync(factura.OrdenId, facturaId, ct))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "La orden conserva un pago de otra factura. Debe resolverse su conciliación antes de otro cobro.");

            // Comprueba que la orden siga lista para entrega y corresponda al cliente de la factura.
            var orden = await ordenes.ObtenerAsync(factura.OrdenId, autorId, rol, ct);
            if (orden is null || orden.Estado != ReglasOrdenes.ListaParaEntrega || orden.ClienteId != factura.ClienteId)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "La orden de la factura debe estar lista para entrega y conservar su cliente histórico.");

            string destino;
            if (factura.DatosEmisionJson is null)
            {
                // Compatibilidad con facturas previas a RF-15. Este destino se toma al cobrar.
                var cliente = await clientes.ObtenerAsync(factura.ClienteId, autorId, rol, ct);
                destino = cliente?.Correo ?? string.Empty;
            }
            else
            {
                // Usa el correo guardado en la cabecera al emitir la factura.
                try
                {
                    destino = JsonSerializer.Deserialize<CabeceraEmision>(factura.DatosEmisionJson)?.Correo ?? string.Empty;
                }
                catch (JsonException)
                {
                    throw new ErrorAdministracion(
                        MotivoAdministracion.Conflicto,
                        "La cabecera histórica de la factura requiere revisión.");
                }
            }

            await facturas.GuardarPagoAsync(
                factura,
                normalizada,
                autorId,
                reloj.GetUtcNow().UtcDateTime,
                destino,
                ct);

            return await facturas.ConsultarPagoAsync(factura, ct);
        }, ct);
    }

    // Busca facturas según los criterios de filtrado proporcionados y devuelve una página de resultados.
    public Task<PaginaFacturas> BuscarAsync(FiltroFacturas filtro, int usuario, string rol, CancellationToken ct) =>
        facturas.BuscarAsync(filtro, usuario, rol, ct);

    public Task<DetalleFactura> DetalleAsync(int id, int usuario, string rol, CancellationToken ct) =>
        facturas.DetalleAsync(id, usuario, rol, ct);

    public Task<byte[]> DocumentoAsync(int id, int usuario, string rol, CancellationToken ct) =>
        facturas.DocumentoAsync(id, usuario, rol, DocumentoFactura.Generar, ct);

    public Task<int> AnularAsync(int id, int autor, string motivo, CancellationToken ct) =>
        facturas.AnularAsync(id, autor, motivo, reloj.GetUtcNow().UtcDateTime, ct);

    public Task<int> ReenviarAsync(int id, int autor, string? destino, CancellationToken ct) =>
        facturas.ReenviarAsync(id, autor, destino?.Trim(), reloj.GetUtcNow().UtcDateTime, ct);

    public Task<DetalleFactura> ReemitirAsync(int id, int autor, string motivo, CancellationToken ct) =>
        facturas.ReemitirAsync(id, autor, motivo, reloj.GetUtcNow().UtcDateTime, ct);
}