using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace PitStop.Entidades.DTOs.Clientes;

public sealed class ConsultaClientesSolicitud
{
    public string? Buscar { get; set; }
    public bool? Activo { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual a uno.")]
    public int Pagina { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")]
    public int TamanoPagina { get; set; } = 20;
}

public sealed class PaginaClientes
{
    public IReadOnlyList<ClienteConsulta> Elementos { get; init; } = System.Array.Empty<ClienteConsulta>();
    public int Pagina { get; init; }
    public int TamanoPagina { get; init; }
    public int TotalRegistros { get; init; }
    public int TotalPaginas { get; init; }
}
