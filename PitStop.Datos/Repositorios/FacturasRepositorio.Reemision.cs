using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.Modelos;

// Reemite una factura pagada y vincula la factura sustituta con el pago original.
namespace PitStop.Datos.Repositorios;

public sealed partial class FacturasRepositorio
{
    public Task<DetalleFactura> ReemitirAsync(
        int id,
        int autor,
        string motivo,
        DateTime ahora,
        CancellationToken ct) =>
        EnTransaccionAsync(autor, async rol =>
        {
            if (rol != "Administrador")
                throw new ErrorAdministracion(MotivoAdministracion.SinPermiso, "Se requiere administrador.");

            motivo = motivo.Trim();
            if (motivo.Length < 10)
                throw new ErrorAdministracion(
                    MotivoAdministracion.DatosInvalidos,
                    "Indica al menos diez caracteres de motivo.");

            await BloquearFacturaAsync(id, ct);

            var anterior = await CargarParaPagoAsync(id, ct)
                ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "Factura inexistente.");

            // Si la misma solicitud ya se procesó, devuelve el detalle de la factura sustituta.
            var sucesora = await db.Facturas
                .Where(f => f.FacturaSustituidaId == id)
                .Select(f => (int?)f.Id)
                .SingleOrDefaultAsync(ct);

            if (sucesora.HasValue && anterior.MotivoAnulacion == motivo)
                return await DetalleAsync(sucesora.Value, autor, rol, ct);

            // La orden debe seguir lista para entrega y pertenecer al mismo cliente de la factura.
            if (anterior.Estado != "Pagada"
                || !await db.OrdenesTrabajo.AnyAsync(
                    o => o.Id == anterior.OrdenId
                        && o.Estado == "Lista para entrega"
                        && o.ClienteId == anterior.ClienteId,
                    ct))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Se requiere factura pagada y orden lista para entrega del mismo cliente.");

            // Basta consultar dos registros para detectar si la orden tiene más de un pago.
            var pagos = await (
                from pago in db.Pagos
                join origen in db.Facturas on pago.FacturaId equals origen.Id
                where origen.OrdenId == anterior.OrdenId
                select new { pago.Id, pago.FacturaId, pago.Monto, origen.ClienteId })
                .Take(2)
                .ToArrayAsync(ct);

            // Verifica el monto, el cliente y la referencia al pago que respalda la factura.
            if (pagos.Length != 1
                || pagos[0].Monto != anterior.Total
                || pagos[0].ClienteId != anterior.ClienteId
                || (anterior.PagoReconocidoId.HasValue
                    ? anterior.PagoReconocidoId != pagos[0].Id
                    : pagos[0].FacturaId != id))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Revisa el pago original y el total de la factura.");

            var detalle = await DetalleAsync(id, autor, rol, ct);
            var destino = await DestinoOriginalAsync(detalle, ct);

            // Asigna un número nuevo y conserva los importes y el vínculo con el pago original.
            var nueva = new Factura
            {
                Numero = await SiguienteNumeroAsync(ct),
                OrdenId = anterior.OrdenId,
                ClienteId = anterior.ClienteId,
                EmitidaPorId = autor,
                FechaEmision = ahora,
                Estado = "Pagada",
                Subtotal = anterior.Subtotal,
                PorcentajeIva = anterior.PorcentajeIva,
                MontoIva = anterior.MontoIva,
                Total = anterior.Total,
                FacturaSustituidaId = anterior.Id,
                PagoReconocidoId = pagos[0].Id
            };

            anterior.Estado = "Anulada";
            anterior.MotivoAnulacion = motivo;

            // Libera el índice único de factura vigente antes de insertar la sustituta, en la misma transacción.
            await db.SaveChangesAsync(ct);

            // Conserva la cabecera y las líneas de emisión y deja el correo de la sustituta en la cola.
            await GuardarEmisionAsync(nueva, detalle.Cabecera, detalle.Lineas, ct);
            AgregarEnvio(nueva.Id, destino, ahora);

            db.Bitacoras.Add(new Bitacora
            {
                Entidad = "Factura",
                EntidadId = id,
                UsuarioId = autor,
                Fecha = ahora,
                Accion = "Sustituir factura",
                Detalle = $"Sustituida por {nueva.Numero}. {motivo}"
            });

            db.Bitacoras.Add(new Bitacora
            {
                Entidad = "Factura",
                EntidadId = nueva.Id,
                UsuarioId = autor,
                Fecha = ahora,
                Accion = "Reconocer pago",
                Detalle = $"Pago {pagos[0].Id} de la orden {anterior.OrdenId}. Sustituye {anterior.Numero}."
            });

            await db.SaveChangesAsync(ct);
            return await DetalleAsync(nueva.Id, autor, rol, ct);
        }, ct);
}