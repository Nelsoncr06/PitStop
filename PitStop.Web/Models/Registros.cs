using System.Text.Json;

namespace PitStop.Web.Models;

// Describe la propiedad y el formato que se muestran en una columna del registro.
public sealed record Columna(string Clave, string Etiqueta, string Formato = "texto");

// Relaciona cada módulo de registros con su ruta de la API y sus columnas visibles.
public sealed record Recurso(string Clave, string Nombre, string Singular, string Ruta, string Icono,
    string? BuscarApi, Columna[] Columnas)
{
    public bool EsCatalogo => Clave is "obd" or "servicios";
    public bool PermiteConsultarInactivos => Clave is "clientes" or "vehiculos" or "usuarios";
    public static Recurso? De(string tipo) => Todos.FirstOrDefault(r => r.Clave == tipo);

    public static readonly Recurso[] Todos =
    [
        new("clientes", "Clientes", "cliente", "api/clientes", "people", "buscar",
            [
                new("nombre", "Nombre"),
                new("identificacion", "Identificación"),
                new("telefono", "Teléfono"),
                new("correo", "Correo"),
                new("activo", "Estado", "estado")
            ]),
        new("vehiculos", "Vehículos", "vehículo", "api/vehiculos", "car-front", "buscar",
            [
                new("placa", "Placa"),
                new("marca", "Marca"),
                new("modelo", "Modelo"),
                new("anio", "Año"),
                new("kilometrajeActual", "Kilometraje", "km"),
                new("activo", "Estado", "estado")
            ]),
        new("usuarios", "Usuarios", "usuario", "api/usuarios", "person-gear", null,
            [
                new("nombre", "Nombre"),
                new("correo", "Correo"),
                new("rol", "Rol"),
                new("activo", "Estado", "estado")
            ]),
        new("obd", "Catálogo OBD-II", "código OBD-II", "api/obd/codigos", "cpu", "busqueda",
            [
                new("codigo", "Código"),
                new("descripcion", "Descripción"),
                new("sistema", "Sistema"),
                new("gravedad", "Gravedad", "estado"),
                new("activo", "Estado", "estado")
            ]),
        new("servicios", "Tipos de servicio", "tipo de servicio", "api/tipos-servicio", "tools", "busqueda",
            [
                new("nombre", "Servicio"),
                new("categoria", "Categoría"),
                new("precioBase", "Precio base", "dinero"),
                new("intervaloKm", "Intervalo", "km"),
                new("intervaloMeses", "Meses"),
                new("activo", "Estado", "estado")
            ])
    ];
}

// Lee propiedades de los registros JSON y les aplica el formato de la columna.
public static class DatosRegistro
{
    public static string Texto(this JsonElement dato, string clave)
    {
        if (!dato.TryGetProperty(clave, out var valor) || valor.ValueKind == JsonValueKind.Null)
            return "";
        return valor.ValueKind switch
        {
            JsonValueKind.True => "Activo",
            JsonValueKind.False => "Inactivo",
            _ => valor.ToString()
        };
    }

    public static bool Activo(this JsonElement dato) =>
        dato.TryGetProperty("activo", out var activo) && activo.ValueKind == JsonValueKind.True;

    public static bool Inactivo(this JsonElement dato) =>
        dato.TryGetProperty("activo", out var activo) && activo.ValueKind == JsonValueKind.False;

    public static string Celda(this JsonElement dato, Columna columna)
    {
        if (!dato.TryGetProperty(columna.Clave, out var valor) || valor.ValueKind == JsonValueKind.Null)
            return "—";
        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetDecimal(out var numero))
        {
            if (columna.Formato == "dinero")
                return Formato.Dinero(numero);
            if (columna.Formato == "km")
                return Formato.Numero(numero) + " km";
        }
        return dato.Texto(columna.Clave);
    }
}

public sealed record ListaRegistros(Recurso Recurso, string? Buscar, bool PuedeCrear,
    Pagina<JsonElement> Activos, Pagina<JsonElement>? Inactivos)
{
    public bool MostrarInactivos => Inactivos is not null;
}

public sealed record ResultadosRegistros(Recurso Recurso, Pagina<JsonElement> Lista, bool Activos);

// Entrega a la ficha el registro consultado y el permiso de edición.
public sealed record FichaRegistro(Recurso Recurso, JsonElement Dato, bool PuedeEditar, string Volver);
