using System.Globalization;
using PitStop.Entidades.DTOs.Facturacion;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace PitStop.LogicaNegocio.Facturacion;

public static class DocumentoFactura
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-CR");
    private static string Importe(decimal valor) => valor.ToString("N2", Cultura);

    public static byte[] Generar(DetalleFactura detalle)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var factura = detalle.Factura;
        var cabecera = detalle.Cabecera;
        var fechaLocal = factura.FechaEmision.ToLocalTime();
        var emision = fechaLocal.ToString("g", CultureInfo.CurrentCulture);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontSize(10));
            page.Header().PaddingBottom(12).Text("Factura " + factura.Numero).Bold().FontSize(20);
            page.Content().Column(col =>
            {
                col.Spacing(5);
                col.Item().Text("Comprobante interno · CRC");
                if (detalle.PagoReconocidoId is int pago)
                    col.Item().Text($"Reemisión de la factura ID {detalle.FacturaSustituidaId}. Pago original #{pago} reconocido.");
                col.Item().Text($"Fecha y hora de emisión (local): {emision}");
                if (cabecera != null)
                {
                    col.Item().Text(cabecera.DatosTaller ?? "Taller sin datos adicionales al emitir");
                    col.Item().Text($"Cliente: {cabecera.Nombre} · {cabecera.Identificacion}");
                    col.Item().Text($"{cabecera.Correo} · {cabecera.Telefono} · {cabecera.Direccion}");
                    col.Item().Text($"Orden {cabecera.NumeroOrden} · Placa {cabecera.Placa} · Entrada {cabecera.KmIngreso} km");
                }
                else col.Item().Text($"Orden ID {factura.OrdenId} · Cliente ID {factura.ClienteId} · Cabecera histórica no disponible.");
                col.Item().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(); c.RelativeColumn(2); c.RelativeColumn(2); });
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Descripción", "Cant.", "Precio", "Importe" }) h.Cell().Text(titulo).Bold();
                    });
                    foreach (var linea in detalle.Lineas)
                    {
                        table.Cell().Text(linea.Descripcion);
                        table.Cell().Text(Importe(linea.Cantidad));
                        table.Cell().Text(Importe(linea.PrecioUnitario));
                        table.Cell().Text(linea.TotalLinea.ToString("0.00##", Cultura));
                    }
                });
                col.Item().AlignRight().Text("Subtotal: " + Importe(detalle.Subtotal));
                col.Item().AlignRight().Text($"IVA ({Importe(detalle.PorcentajeIva)} %): {Importe(detalle.MontoIva)}");
                col.Item().AlignRight().Text("Total CRC: " + Importe(factura.Total)).Bold();
            });
            page.Footer().AlignRight().Text(t => { t.Span("Página "); t.CurrentPageNumber(); });
        })).GeneratePdf();
    }
}
