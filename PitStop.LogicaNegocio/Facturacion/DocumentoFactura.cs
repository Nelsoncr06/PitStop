using System;
using System.Globalization;
using PitStop.Entidades.DTOs.Facturacion;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PitStop.LogicaNegocio.Facturacion;

// Compone el pdf original que el repositorio archiva para descarga y envío por correo.
// Usa los datos de emisión y los importes que recibe en DetalleFactura.
public static class DocumentoFactura
{
    // Centraliza los colores de la marca y los tonos que se reutilizan en el documento.
    private const string Tinta = "#182A3B";
    private const string TextoSecundario = "#43596B";
    private const string Coral = "#FF7061";
    private const string Fondo = "#F1F5F8";
    private const string Borde = "#D5DFE6";
    private const string Blanco = "#FFFFFF";

    // Usa el formato de Costa Rica para presentar fechas, cantidades e importes.
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-CR");
    // Resuelve la zona horaria de Costa Rica con el identificador del sistema operativo.
    private static readonly TimeZoneInfo ZonaTaller = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Central America Standard Time" : "America/Costa_Rica");

    // Compone el documento con QuestPDF y devuelve el PDF como un arreglo de bytes.
    public static byte[] Generar(DetalleFactura detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        // Configura la licencia comunitaria de QuestPDF antes de generar el documento.
        QuestPDF.Settings.License = LicenseType.Community;

        return Document.Create(documento => documento.Page(pagina =>
        {
            // Define el tamaño carta, los márgenes y la tipografía base de todas las páginas.
            pagina.Size(PageSizes.Letter);
            pagina.MarginHorizontal(38);
            pagina.MarginVertical(30);
            pagina.DefaultTextStyle(e => e.FontFamily("Lato").FontSize(10).FontColor(Tinta));

            pagina.Header().Element(c => Encabezado(c, detalle.Factura.Numero));
            pagina.Content().PaddingVertical(17).Column(columna =>
            {
                columna.Spacing(16);
                columna.Item().Element(c => DatosEmision(c, detalle));
                // Muestra la referencia a la factura sustituida y al pago original si la reemisión lo reconoce.
                if (detalle.PagoReconocidoId is int pago)
                {
                    columna.Item().BorderLeft(3).BorderColor(Coral).Background(Fondo).Padding(9)
                        .Text($"Reemisión de la factura ID {detalle.FacturaSustituidaId}. Pago original #{pago} reconocido.");
                }

                columna.Item().Element(c => Partidas(c, detalle));
            });
            pagina.Footer().Element(c => Pie(c, detalle.Factura.Numero));
        })).GeneratePdf();
    }

    // Coloca la marca del taller a la izquierda y el número de factura a la derecha.
    private static void Encabezado(IContainer contenedor, string numero)
    {
        contenedor.BorderBottom(3).BorderColor(Coral).Background(Tinta)
            .PaddingHorizontal(18).PaddingVertical(14).Row(fila =>
            {
                fila.RelativeItem().AlignMiddle().Column(columna =>
                {
                    columna.Item().Text(marca =>
                    {
                        marca.DefaultTextStyle(e => e.FontSize(29).Black().Italic());
                        marca.Span("Pit").FontColor(Blanco);
                        marca.Span("Stop").FontColor(Coral);
                    });
                    columna.Item().Text("TALLER MECÁNICO").FontSize(8).SemiBold().FontColor(Blanco);
                });
                fila.RelativeItem().AlignMiddle().Column(columna =>
                {
                    columna.Item().AlignRight().Text("FACTURA DE SERVICIO").FontSize(9).Bold().FontColor(Blanco);
                    columna.Item().AlignRight().Text(numero).FontSize(23).Bold().FontColor(Blanco);
                });
            });
    }

    // Presenta la emisión y los datos disponibles del taller, el cliente y la orden de trabajo.
    private static void DatosEmision(IContainer contenedor, DetalleFactura detalle)
    {
        var factura = detalle.Factura;
        var cabecera = detalle.Cabecera;
        // La API y los datetime de SQL representan un instante UTC, aun si llegan sin Kind.
        var fecha = factura.FechaEmision;
        // Convierte a UTC los valores marcados como locales antes de presentar la hora de Costa Rica.
        var utc = fecha.Kind == DateTimeKind.Local ? fecha.ToUniversalTime() : fecha;
        var emision = TimeZoneInfo.ConvertTimeFromUtc(utc, ZonaTaller).ToString("dd/MM/yyyy HH:mm", Cultura);

        contenedor.Column(columna =>
        {
            columna.Spacing(11);
            // Presenta el tipo de comprobante junto a la fecha y hora de emisión.
            columna.Item().Row(fila =>
            {
                fila.RelativeItem().Column(izquierda =>
                {
                    izquierda.Item().Element(c => Etiqueta(c, "DOCUMENTO"));
                    izquierda.Item().Text("Comprobante interno · CRC").SemiBold();
                });
                fila.RelativeItem().AlignRight().Column(derecha =>
                {
                    derecha.Item().AlignRight().Element(c => Etiqueta(c, "EMISIÓN · HORA DE COSTA RICA"));
                    derecha.Item().AlignRight().Text(emision).SemiBold();
                });
            });

            // Incluye la información adicional del taller cuando la cabecera contiene ese dato.
            if (!string.IsNullOrWhiteSpace(cabecera?.DatosTaller))
            {
                columna.Item().BorderTop(0.6f).BorderColor(Borde).PaddingTop(6)
                    .Text(cabecera.DatosTaller).FontSize(9).FontColor(TextoSecundario);
            }

            // Agrupa los datos del cliente y la orden. En facturas sin cabecera muestra el ID del cliente y de la orden.
            columna.Item().Background(Fondo).Padding(13).Row(fila =>
            {
                fila.Spacing(16);
                fila.RelativeItem(3).Column(cliente =>
                {
                    cliente.Spacing(3);
                    cliente.Item().Element(c => Etiqueta(c, "CLIENTE"));
                    if (cabecera is null)
                    {
                        cliente.Item().Text($"Cliente ID {factura.ClienteId}").SemiBold();
                        return;
                    }
                    cliente.Item().Text(cabecera.Nombre).FontSize(13).Bold();
                    cliente.Item().Text($"Identificación {cabecera.Identificacion}");
                    // Incluye los datos de contacto disponibles en la cabecera.
                    if (!string.IsNullOrWhiteSpace(cabecera.Correo))
                        cliente.Item().Text(cabecera.Correo);
                    if (!string.IsNullOrWhiteSpace(cabecera.Telefono))
                        cliente.Item().Text($"Tel. {cabecera.Telefono}");
                    if (!string.IsNullOrWhiteSpace(cabecera.Direccion))
                        cliente.Item().Text(cabecera.Direccion);
                });
                fila.RelativeItem(2).BorderLeft(1).BorderColor(Borde).PaddingLeft(14).Column(orden =>
                {
                    orden.Spacing(3);
                    orden.Item().Element(c => Etiqueta(c, "ORDEN DE TRABAJO"));
                    if (cabecera is null)
                    {
                        orden.Item().Text($"Orden ID {factura.OrdenId}").SemiBold();
                        return;
                    }
                    orden.Item().Text(cabecera.NumeroOrden).FontSize(13).Bold();
                    orden.Item().Text($"Placa {cabecera.Placa}");
                    orden.Item().Text($"Kilometraje de ingreso {cabecera.KmIngreso.ToString("N0", Cultura)} km");
                });
            });
            if (cabecera is null)
                columna.Item().Text("Los datos de emisión detallados no están disponibles para esta factura histórica.")
                    .FontSize(9).FontColor(TextoSecundario);
        });
    }

    // Organiza las partidas de servicios y repuestos con sus cantidades, precios e importes.
    // QuestPDF repite los encabezados si las líneas continúan en otra página.
    private static void Partidas(IContainer contenedor, DetalleFactura detalle)
    {
        var lineas = detalle.Lineas;
        contenedor.Table(tabla =>
        {
            ColumnasPartidas(tabla);
            tabla.Header(cabecera =>
            {
                cabecera.Cell().ColumnSpan(4).PaddingBottom(7).Text("Servicios y repuestos").FontSize(14).Bold();
                TituloColumna(cabecera.Cell(), "Descripción", false);
                TituloColumna(cabecera.Cell(), "Cantidad", true);
                TituloColumna(cabecera.Cell(), "Precio unitario", true);
                TituloColumna(cabecera.Cell(), "Importe", true);
            });

            // Reserva la última partida para el bloque de cierre, junto al resumen de importes.
            for (int i = 0; i < lineas.Count - 1; i++)
                FilaPartida(tabla, lineas[i], i);

            // Agrupa la última línea con el total para que el importe conserve su contexto al paginar.
            tabla.Cell().ColumnSpan(4).PreventPageBreak().Column(cierre =>
            {
                if (lineas.Count > 0)
                {
                    cierre.Item().Table(ultima =>
                    {
                        ColumnasPartidas(ultima);
                        FilaPartida(ultima, lineas[^1], lineas.Count - 1);
                    });
                }
                // Solicita que el cuadro de totales se mantenga completo en una sola página.
                cierre.Item().PaddingTop(16).AlignRight().Width(240).ShowEntire().Element(c => Totales(c, detalle));
            });
        });
    }

    // Comparte la distribución de columnas entre la tabla principal y la de la última partida.
    private static void ColumnasPartidas(TableDescriptor tabla) =>
        tabla.ColumnsDefinition(columnas =>
        {
            // Destina el espacio flexible a la descripción y fija el ancho de las columnas numéricas.
            columnas.RelativeColumn();
            columnas.ConstantColumn(74);
            columnas.ConstantColumn(100);
            columnas.ConstantColumn(110);
        });

    // Dibuja una partida y alterna el color de fondo de acuerdo con su posición.
    private static void FilaPartida(TableDescriptor tabla, LineaFacturaEmitida linea, int indice)
    {
        string fondo = indice % 2 == 0 ? Blanco : Fondo;
        Celda(tabla.Cell(), fondo).Text(linea.Descripcion);
        // Alinea las cifras y muestra hasta dos decimales en la cantidad y hasta cuatro en el importe de línea.
        Celda(tabla.Cell(), fondo).AlignRight().Text(linea.Cantidad.ToString("0.##", Cultura));
        Celda(tabla.Cell(), fondo).AlignRight().Text(Importe(linea.PrecioUnitario));
        Celda(tabla.Cell(), fondo).AlignRight().Text(linea.TotalLinea.ToString("#,##0.00##", Cultura)).SemiBold();
    }

    // Aplica el estilo de encabezado y ajusta su alineación según la columna.
    private static void TituloColumna(IContainer contenedor, string texto, bool derecha)
    {
        var celda = contenedor.Background(Tinta).PaddingHorizontal(8).PaddingVertical(6);
        (derecha ? celda.AlignRight() : celda).Text(texto).FontSize(9).SemiBold().FontColor(Blanco);
    }

    // Aplica el fondo, el borde, el relleno y la tipografía comunes a cada celda.
    private static IContainer Celda(IContainer contenedor, string fondo) =>
        contenedor.BorderBottom(0.5f).BorderColor(Borde).Background(fondo)
            .PaddingHorizontal(8).PaddingVertical(7).DefaultTextStyle(e => e.FontSize(9.5f));

    // Presenta el subtotal, el porcentaje y el monto del IVA, y el total en colones.
    private static void Totales(IContainer contenedor, DetalleFactura detalle)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(5);
            FilaImporte(columna.Item().PaddingHorizontal(10), "Subtotal", Importe(detalle.Subtotal));
            FilaImporte(columna.Item().PaddingHorizontal(10),
                $"IVA ({detalle.PorcentajeIva.ToString("0.##", Cultura)} %)", Importe(detalle.MontoIva));
            // Resalta el importe final con el fondo oscuro y el acento coral.
            var total = columna.Item().PaddingTop(2).Background(Tinta).BorderLeft(3).BorderColor(Coral)
                .PaddingHorizontal(10).PaddingVertical(9)
                .DefaultTextStyle(e => e.FontSize(14).Bold().FontColor(Blanco));
            FilaImporte(total, "Total CRC", Importe(detalle.Factura.Total));
        });
    }

    // Distribuye la etiqueta a la izquierda y el importe a la derecha.
    private static void FilaImporte(IContainer contenedor, string etiqueta, string importe) =>
        contenedor.Row(fila =>
        {
            fila.RelativeItem().Text(etiqueta);
            fila.AutoItem().Text(importe);
        });

    // Aplica separador de miles y dos decimales según la cultura del comprobante.
    private static string Importe(decimal valor) => valor.ToString("N2", Cultura);

    // Unifica el estilo de las etiquetas de los datos de emisión.
    private static void Etiqueta(IContainer contenedor, string texto) =>
        contenedor.Text(texto).FontSize(8).Bold().FontColor(TextoSecundario);

    // Repite el número de factura y muestra la página actual y la cantidad total de páginas.
    private static void Pie(IContainer contenedor, string numero) =>
        contenedor.BorderTop(1).BorderColor(Borde).PaddingTop(6)
            .DefaultTextStyle(e => e.FontSize(8.5f).FontColor(TextoSecundario)).Row(fila =>
            {
                fila.RelativeItem().Text($"PitStop  ·  {numero}");
                fila.AutoItem().Text(texto =>
                {
                    texto.Span("Página ");
                    texto.CurrentPageNumber();
                    texto.Span(" de ");
                    texto.TotalPages();
                });
            });
}