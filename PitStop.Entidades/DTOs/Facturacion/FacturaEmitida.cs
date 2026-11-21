using System;
using System.Collections.Generic;

// Esta clase representa la factura tal como fue emitida, con los datos del cliente y del taller en el momento de la emisión.
// Es utilizada por las otras capas de la aplicación para mostrar la información de la factura, sin exponer los datos de acceso del cliente ni la configuración de SMTP.
namespace PitStop.Entidades.DTOs.Facturacion;

// Datos tal como figuraban al emitir. La cuenta de acceso del cliente y la configuración
// de SMTP nunca forman parte del documento.
public sealed record CabeceraEmision(string? DatosTaller, string NumeroOrden, string Placa,
    int KmIngreso, string Identificacion, string Nombre, string Correo, string Telefono, string? Direccion);

public sealed record LineaFacturaEmitida(string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal TotalLinea);

public sealed record FacturaEmitida(int Id, string Numero, int OrdenId, int ClienteId,
    DateTime FechaEmision, string Estado, CabeceraEmision Cabecera, IReadOnlyList<LineaFacturaEmitida> Lineas,
    decimal Subtotal, decimal PorcentajeIva, decimal MontoIva, decimal Total);
