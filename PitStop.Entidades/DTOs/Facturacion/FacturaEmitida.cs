using System;
using System.Collections.Generic;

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
