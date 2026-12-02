using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;

namespace PitStop.Web.Models;

// Define los roles de PitStop y las operaciones de caja y taller que comparten.
public static class Roles
{
    public const string Admin = "Administrador", Recepcion = "Recepcionista", Mecanico = "Mecánico", Cliente = "Cliente";
    public const string Caja = Admin + "," + Recepcion;
    public const string Tecnicos = Admin + "," + Mecanico;
    public const string Personal = Caja + "," + Mecanico;
    public const string LecturaFacturas = Caja + "," + Cliente;
    public static bool EsCaja(this ClaimsPrincipal user) => user.IsInRole(Admin) || user.IsInRole(Recepcion);
    public static bool EsTecnico(this ClaimsPrincipal user) => user.IsInRole(Admin) || user.IsInRole(Mecanico);
}

// Presenta fechas en la zona del taller e importes en colones costarricenses.
public static class Formato
{
    public static readonly CultureInfo CostaRica = CultureInfo.GetCultureInfo("es-CR");
    private static readonly TimeZoneInfo Zona = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Central America Standard Time" : "America/Costa_Rica");
    public static DateOnly Hoy => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zona).Date);
    public static string HoraActual => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zona).ToString("HH:mm", CostaRica);
    public static string Dinero(decimal monto) => "₡" + monto.ToString("N2", CostaRica);
    public static string Numero(decimal valor) => valor.ToString("#,##0.##", CostaRica);
    public static string Fecha(DateTime fecha) => EnHoraDelTaller(fecha).ToString("dd/MM/yyyy", CostaRica);
    public static string FechaHora(DateTime fecha) => EnHoraDelTaller(fecha).ToString("dd/MM/yyyy HH:mm", CostaRica);

    // SQL puede devolver UTC sin Kind y JSON puede deserializar un desplazamiento como Local.
    private static DateTime EnHoraDelTaller(DateTime fecha) =>
        TimeZoneInfo.ConvertTimeFromUtc(fecha.Kind == DateTimeKind.Local ? fecha.ToUniversalTime() : fecha, Zona);

    public static string Iso(DateOnly? fecha) => fecha?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    public static string Color(string? estado) => estado switch
    {
        "Recibida" or "Próximo" => "azul",
        "En diagnóstico" or "Media" => "violeta",
        "En reparación" or "Pendiente" => "ambar",
        "Lista para entrega" or "Pagada" or "Enviado" or "Activo" => "verde",
        "Cancelada" or "Anulada" or "Fallido" or "Vencido" or "Alta" => "rojo",
        _ => "gris"
    };
}

// Identifica los estados de la orden que habilitan acciones en las vistas.
public static class Estados
{
    public const string Recibida = "Recibida", Diagnostico = "En diagnóstico", Reparacion = "En reparación",
        Lista = "Lista para entrega", Entregada = "Entregada", Cancelada = "Cancelada";
    public static readonly string[] Progreso = [Recibida, Diagnostico, Reparacion, Lista, Entregada];
    public static readonly string[] Todos = [.. Progreso, Cancelada];
    public static bool Abierta(string estado) => estado != Entregada && estado != Cancelada;
    public static bool EnTrabajo(string estado) => estado is Diagnostico or Reparacion;
}

// Valida los campos que la web envía al inicio de sesión.
public sealed class LoginForm
{
    [Required(ErrorMessage = "Escribe tu correo."), EmailAddress(ErrorMessage = "Escribe un correo válido.")]
    public string Correo { get; set; } = "";
    [Required(ErrorMessage = "Escribe tu contraseña.")]
    public string Contrasena { get; set; } = "";
}

// Recibe el token y su vencimiento UTC al iniciar o renovar la sesión.
public sealed record TokenApi(string Token, DateTimeOffset FechaExpiracionUtc);

// Asocia el mensaje de la pantalla de error con su código HTTP.
public sealed record Aviso(int Codigo, string Mensaje);

// Relaciona el valor que envía un selector con la etiqueta que lee el usuario.
public sealed record Opcion(string Valor, string Etiqueta);

// Lee la paginación de la API y calcula la última página cuando el contrato omite ese dato.
public sealed class Pagina<T>
{
    public List<T> Elementos { get; init; } = [];
    public int PaginaActual => Math.Max(1, PaginaApi);

    [System.Text.Json.Serialization.JsonPropertyName("pagina")]
    public int PaginaApi { get; init; } = 1;
    public int TamanoPagina { get; init; } = 20;
    public int TotalRegistros { get; init; }
    public int? TotalPaginas { get; init; }
    public int Ultima => Math.Max(1, TotalPaginas ?? (int)Math.Ceiling(TotalRegistros / (double)Math.Max(1, TamanoPagina)));
}

// Representa la ficha del vehículo, su propietario actual y el kilometraje registrado.
public sealed record Vehiculo(int Id, int ClienteId, string Placa, string Marca, string Modelo, int Anio,
    string Color, string Combustible, string? Vin, int KilometrajeActual, bool Activo);

// Identifica las cuentas de mecánicos disponibles para una asignación.
public sealed record Mecanico(int Id, string Nombre);

// Contiene la descripción y la gravedad de un código OBD-II consultado.
public sealed class Codigo
{
    public int Id { get; init; }
    [System.Text.Json.Serialization.JsonPropertyName("codigo")]
    public string Clave { get; init; } = "";
    public string Descripcion { get; init; } = "";
    public string CausasProbables { get; init; } = "";
    public string Sistema { get; init; } = "";
    public string Gravedad { get; init; } = "";
    public bool Activo { get; init; }
}

// Representa un servicio del catálogo y su precio de referencia.
public sealed record TipoServicio(int Id, string Nombre, string Categoria, decimal PrecioBase, bool Activo);

// Contiene la cantidad, el precio y el importe de un servicio o repuesto de la orden.
public sealed record Linea(int Id, string Tipo, int? TipoServicioId, string Descripcion, decimal Cantidad,
    decimal PrecioUnitario, decimal TotalLinea);

// Reúne los datos de ingreso, el estado y el detalle técnico que devuelve la API.
public sealed class Orden
{
    public int Id { get; init; }
    public string Numero { get; init; } = "";
    public int VehiculoId { get; init; }
    public string Placa { get; init; } = "";
    public int ClienteId { get; init; }
    public string ClienteNombre { get; init; } = "";
    public int? MecanicoId { get; init; }
    public string? MecanicoNombre { get; init; }
    public string Estado { get; init; } = "";
    public int KmIngreso { get; init; }
    public string Motivo { get; init; } = "";
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaEntrega { get; init; }
    public string? ObservacionesDiagnostico { get; init; }
    public string? MotivoCancelacion { get; init; }
    public List<Linea> Detalles { get; init; } = [];
    public List<Codigo> CodigosObd { get; init; } = [];
    public decimal Subtotal { get; init; }
}

// Resume un comprobante e identifica la orden y el cliente a los que pertenece.
public sealed record FilaFactura(int Id, string Numero, int OrdenId, int ClienteId, DateTime FechaEmision,
    string Estado, decimal Total);

// Conserva los datos del taller y del cliente registrados al emitir el comprobante.
public sealed record Cabecera(string? DatosTaller, string NumeroOrden, string Placa, int KmIngreso, string Nombre,
    string Identificacion, string Correo, string Telefono, string? Direccion);

// Presenta los importes fijados para una línea del comprobante.
public sealed record LineaFactura(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal TotalLinea);

// Agrupa la emisión, los totales, el último envío y las referencias de reemisión.
public sealed record DetalleFactura(FilaFactura Factura, Cabecera? Cabecera, decimal Subtotal, decimal PorcentajeIva,
    decimal MontoIva, List<LineaFactura> Lineas, string? MotivoAnulacion, string? EstadoUltimoEnvio,
    int? FacturaSustituidaId, int? PagoReconocidoId);

// Recupera el identificador devuelto al emitir una factura.
public sealed record IdCreado(int Id);

// Identifica la solicitud de reenvío aceptada por la API.
public sealed record EnvioCreado(int EnvioId);

// Identifica el pago confirmado y la solicitud inicial de envío de la factura.
public sealed record PagoConfirmado(int Id, int? EnvioCorreoId);

// Describe el mantenimiento previsto y su vencimiento por kilometraje o fecha.
public sealed record Alerta(int Id, int VehiculoId, string Servicio, string Estado, int? KmVencimiento, DateTime? FechaVencimiento);

// Recibe la cantidad de órdenes de un período agrupadas por su estado actual.
public sealed record PorEstado(string Estado, long Cantidad);

// Expresa cuántas órdenes entregadas incluyen el servicio durante el período.
public sealed record Reparacion(string Servicio, long Ordenes);

// Recibe la cantidad de documentos o pagos y el importe que calculó el reporte.
public sealed record Ingreso(long Cantidad, decimal Monto);

// Identifica una factura pendiente emitida en el período de consulta.
public sealed record Pendiente(int Id, string Numero, int OrdenId, DateTime FechaEmisionUtc, decimal Total);

// Reúne los cinco resultados para el mismo rango de fechas del taller.
public sealed record Reportes(DateOnly? Desde, DateOnly? Hasta, List<PorEstado> Estados, List<Reparacion> Reparaciones,
    Ingreso Facturado, Ingreso Pagado, List<Pendiente> Pendientes);

// Relaciona la etiqueta de un mes con el número de órdenes creadas.
public sealed record ActividadMes(string Mes, long Cantidad);

// Proporciona al panel los indicadores y accesos correspondientes al rol.
public sealed record Panel(Pagina<Orden> Ordenes, int Clientes, int Vehiculos, Ingreso? Cobros,
    List<PorEstado> Estados, List<Codigo> Codigos, string? Busqueda, IReadOnlyList<ActividadMes>? Meses = null,
    string? RutaReportes = null);

// Combina la orden con la ficha visible del vehículo, su factura y la ruta de regreso.
public sealed record VistaOrden(Orden Orden, DetalleFactura? Factura, Vehiculo? Vehiculo, string? RutaLista = null);

// Presenta el comprobante y el estado de la orden que puede consultar el personal de caja.
public sealed record VistaFactura(DetalleFactura Detalle, string? EstadoOrden);

// Agrupa el estado, los servicios, las alertas y las facturas del vehículo seleccionado.
public sealed record PortalCliente(List<Vehiculo> Vehiculos, Vehiculo? Seleccion, Orden? Actual,
    Pagina<Orden> Historial, List<Alerta> Alertas, Pagina<FilaFactura> Facturas);

// Identifica una placa presente en los servicios entregados al cliente.
public sealed record VehiculoConHistorial(int Id, string Placa);

// Asocia la página de servicios con la ficha del vehículo cuando aún es visible.
public sealed record Historial(Vehiculo? Vehiculo, Pagina<Orden> Ordenes);

// Indica a la vista compartida qué página e identificador de consulta debe enlazar.
public sealed record Paginacion(int Actual, int Ultima, int Total, string Parametro = "pagina", string? Ancla = null);
