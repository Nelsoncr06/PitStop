using System.Globalization;
using PitStop.Entidades.DTOs.Facturacion;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

// Genera el PDF del comprobante interno a partir del detalle de la factura.
// se comunica con el repositorio de facturación para obtener los datos necesarios para la generación del documento.
namespace PitStop.LogicaNegocio.Facturacion;

public static class DocumentoFactura
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-CR");

    private static string Importe(decimal valor) => valor.ToString("N2", Cultura);

    public static byte[] Generar(DetalleFactura detalle)
    {
        // Configura la licencia de QuestPDF para uso comunitario.
        QuestPDF.Settings.License = LicenseType.Community;
        var factura = detalle.Factura;
        var cabecera = detalle.Cabecera;

        // Muestra la fecha de emisión en la zona horaria local del servidor.
        var fechaLocal = factura.FechaEmision.ToLocalTime();
        var emision = fechaLocal.ToString("g", CultureInfo.CurrentCulture);

        // Genera el documento PDF utilizando QuestPDF.
        return Document.Create(doc => doc.Page(page =>
        { // Configura el diseño de la página, incluyendo márgenes, estilo de texto predeterminado, encabezado y contenido.
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontSize(10));
            page.Header().PaddingBottom(12).Text("Factura " + factura.Numero).Bold().FontSize(20);

            page.Content().Column(col =>
            {
                col.Spacing(5);
                col.Item().Text("Comprobante interno · CRC");

                if (detalle.PagoReconocidoId is int pago)
                    col.Item().Text(
                        $"Reemisión de la factura ID {detalle.FacturaSustituidaId}. Pago original #{pago} reconocido.");

                col.Item().Text($"Fecha y hora de emisión (local): {emision}");

                // Usa los datos de la cabecera guardada al emitir la factura.
                if (cabecera != null)
                {
                    col.Item().Text(cabecera.DatosTaller ?? "Taller sin datos adicionales al emitir");
                    col.Item().Text($"Cliente: {cabecera.Nombre} · {cabecera.Identificacion}");
                    col.Item().Text($"{cabecera.Correo} · {cabecera.Telefono} · {cabecera.Direccion}");
                    col.Item().Text(
                        $"Orden {cabecera.NumeroOrden} · Placa {cabecera.Placa} · Entrada {cabecera.KmIngreso} km");
                }
                else
                    // Si no hay cabecera, muestra un mensaje indicando que la información histórica no está disponible.
                    col.Item().Text(
                        $"Orden ID {factura.OrdenId} · Cliente ID {factura.ClienteId} · Cabecera histórica no disponible.");

                col.Item().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(4);
                        c.RelativeColumn();
                        c.RelativeColumn(2);
                        c.RelativeColumn(2);
                    });

                    // Agrega los encabezados de las columnas de la tabla de detalle de la factura.
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Descripción", "Cant.", "Precio", "Importe" })
                            h.Cell().Text(titulo).Bold();
                    });

                    // Agrega las filas de la tabla con los detalles de cada línea de la factura.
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

            page.Footer().AlignRight().Text(t =>
            {
                t.Span("Página ");
                t.CurrentPageNumber();
            });
        })).GeneratePdf();
    }
}