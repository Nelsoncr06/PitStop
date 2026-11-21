using System;
using System.Collections.Generic;
using System.Linq;
using PitStop.Entidades.DTOs.Catalogos;

namespace PitStop.Entidades.DTOs.Ordenes;
// DTOs para la consulta de órdenes de trabajo.
// se compartirán entre el listado y el detalle de la orden,
// por eso se separa en dos clases: OrdenResumen y OrdenConsulta.

// Cabecera usada por el listado; el detalle extiende el mismo contrato.
public class OrdenResumen
{
    public int Id { get; init; }
    public string Numero { get; init; } = string.Empty;
    public int VehiculoId { get; init; }
    public string Placa { get; init; } = string.Empty;
    public int ClienteId { get; init; }
    public string ClienteNombre { get; init; } = string.Empty;
    public int? MecanicoId { get; init; }
    public string? MecanicoNombre { get; init; }
    public int CreadaPorId { get; init; }
    public string Estado { get; init; } = string.Empty;
    public int KmIngreso { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaEntrega { get; init; }
}
public sealed class OrdenConsulta : OrdenResumen
{
    public string? ObservacionesDiagnostico { get; init; }
    public string? MotivoCancelacion { get; init; }
    public IReadOnlyList<LineaOrdenConsulta> Detalles { get; set; } = Array.Empty<LineaOrdenConsulta>();
    public IReadOnlyList<CodigoObdConsulta> CodigosObd { get; set; } = Array.Empty<CodigoObdConsulta>();
    public decimal Subtotal => Detalles.Sum(l => l.TotalLinea);
}
//se usa para el detalle de la orden, y para el listado de órdenes, ya que se comparte la misma información.
//se separa en dos clases para poder extender la información del detalle sin afectar el listado.
// se comunica con el front-end a través de la API, y se usa para mapear la información de la base de datos a un objeto DTO que se pueda serializar a JSON.
public sealed class LineaOrdenConsulta
{
    public int Id { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public int? TipoServicioId { get; init; }
    public string Descripcion { get; init; } = string.Empty;
    public decimal Cantidad { get; init; }
    public decimal PrecioUnitario { get; init; }
    public decimal TotalLinea => ReglasOrdenes.TotalLinea(Cantidad, PrecioUnitario);
}

public sealed class PaginaOrdenes
{
    public IReadOnlyList<OrdenResumen> Elementos { get; init; } = Array.Empty<OrdenResumen>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}
