using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Controllers;

// Reutiliza las pantallas de lista, ficha y edición para clientes, vehículos, usuarios y catálogos.
[Route("registros"), Authorize(Roles = Roles.Personal)]
public sealed class RegistrosController(PitStopApi api, Selectores selectores) : ControlTaller(api)
{
    // Restringe el acceso a las fichas y a las cuentas de usuario según el rol.
    private bool PuedeVer(Recurso recurso) => recurso.Clave switch
    {
        "usuarios" => User.IsInRole(Roles.Admin),
        "clientes" => User.EsCaja(),
        _ => true
    };
    private bool PuedeEditar(Recurso recurso) =>
        recurso.Clave is "clientes" or "vehiculos" ? User.EsCaja() : User.IsInRole(Roles.Admin);

    // Pagina las cuentas en la web y usa la paginación de la API para los demás registros.
    [HttpGet("{tipo}")]
    public async Task<IActionResult> Index(string tipo, string? buscar, int pagina = 1, CancellationToken ct = default)
    {
        var recurso = Recurso.De(tipo);
        if (recurso is null)
            return NotFound();
        if (!PuedeVer(recurso))
            return Forbid();
        pagina = Math.Max(1, pagina);
        Pagina<JsonElement> lista;
        if (tipo == "usuarios")
        {
            var usuarios = await Api.Get<List<JsonElement>>(recurso.Ruta, ct);
            var datos = usuarios.Where(u => string.IsNullOrWhiteSpace(buscar) ||
                recurso.Columnas.Any(c => u.Texto(c.Clave).Contains(buscar.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
            var indice = Math.Min(pagina, Math.Max(1, (datos.Count + 19) / 20));
            lista = new()
            {
                Elementos = datos.Skip((indice - 1) * 20).Take(20).ToList(),
                PaginaApi = indice,
                TamanoPagina = 20,
                TotalRegistros = datos.Count
            };
        }
        else
        {
            lista = await Api.Get<Pagina<JsonElement>>(Ruta(recurso.Ruta, (recurso.BuscarApi!, buscar?.Trim()),
                ("pagina", pagina), ("tamanoPagina", 20)), ct);
        }
        return View(new ListaRegistros(recurso, lista, buscar, PuedeEditar(recurso)));
    }

    [HttpGet("{tipo}/{id:int:min(1)}")]
    public async Task<IActionResult> Ficha(string tipo, int id, CancellationToken ct)
    {
        var recurso = Recurso.De(tipo);
        if (recurso is null)
            return NotFound();
        if (!PuedeVer(recurso))
            return Forbid();
        var registro = await Api.Get<JsonElement>($"{recurso.Ruta}/{id}", ct);
        return View(new FichaRegistro(recurso, registro, PuedeEditar(recurso)));
    }

    // Selecciona los campos del recurso y registra el alta o la edición.
    [AcceptVerbs("GET", "POST"), Route("{tipo}/nuevo"), Route("{tipo}/{id:int:min(1)}/editar")]
    public async Task<IActionResult> Editar(string tipo, [FromRoute] int? id, [FromQuery] int? clienteId, CancellationToken ct)
    {
        var recurso = Recurso.De(tipo);
        if (recurso is null)
            return NotFound();
        if (!PuedeEditar(recurso))
            return Forbid();
        var path = id.HasValue ? $"{recurso.Ruta}/{id}" : recurso.Ruta;
        var ficha = id.HasValue ? await Api.Get<JsonElement>(path, ct) : (JsonElement?)null;
        var campos = await Campos(tipo, id.HasValue, ficha, ct);
        var volver = $"/registros/{tipo}" + (id.HasValue ? $"/{id}" : "");
        var nuevoVehiculo = tipo == "vehiculos" && id is null && clienteId is > 0;
        if (nuevoVehiculo)
            volver = Url.Action(nameof(OrdenesController.Nueva), "Ordenes", new
            {
                clienteId
            }) ?? volver;

        var editor = new Editor((id.HasValue ? "Editar " : "Registrar ") + recurso.Singular, volver, "Guardar", campos);
        if (ficha.HasValue)
            editor.Cargar(ficha.Value);
        if (nuevoVehiculo)
            editor.Valores["clienteId"] = clienteId.ToString();

        return await Formulario(editor, async body =>
        {
            var result = await Api.Send<JsonElement>(id.HasValue ? HttpMethod.Put : HttpMethod.Post, path, body, ct);
            var destino = id?.ToString() ?? result.Texto("id");
            return Exito("Los datos se guardaron.", $"/registros/{tipo}/{destino}");
        }, ct);
    }

    // Solicita la baja lógica del registro después de la confirmación.
    [AcceptVerbs("GET", "POST"), Route("{tipo}/{id:int:min(1)}/inactivar")]
    public async Task<IActionResult> Inactivar(string tipo, int id, CancellationToken ct)
    {
        var recurso = Recurso.De(tipo);
        if (recurso is null)
            return NotFound();
        if (!PuedeEditar(recurso))
            return Forbid();
        var ficha = await Api.Get<JsonElement>($"{recurso.Ruta}/{id}", ct);
        var nombre = ficha.Texto(recurso.Columnas[0].Clave);
        var editor = new Editor("Inactivar " + recurso.Singular, $"/registros/{tipo}/{id}", "Confirmar inactivación", [])
        {
            Contexto = $"El registro «{nombre}» quedará inactivo.",
            Confirmacion = "¿Confirmar la inactivación?"
        };
        return await Formulario(editor, async _ =>
        {
            await Api.Send(HttpMethod.Patch, $"{recurso.Ruta}/{id}/inactivar", null, ct);
            return Exito("El registro quedó inactivo.", $"/registros/{tipo}");
        }, ct);
    }

    // Transfiere la ficha actual del vehículo al cliente seleccionado.
    [AcceptVerbs("GET", "POST"), Route("vehiculos/{id:int:min(1)}/propietario"), Authorize(Roles = Roles.Caja)]
    public async Task<IActionResult> Propietario(int id, CancellationToken ct)
    {
        var vehiculo = await Api.Get<Vehiculo>($"api/vehiculos/{id}", ct);
        var campo = await selectores.Referencia("clienteId", "Nuevo propietario", "clientes", true, ct);
        var editor = new Editor("Cambiar propietario", $"/registros/vehiculos/{id}", "Confirmar transferencia", [campo])
        {
            Contexto = $"{vehiculo.Placa} · {vehiculo.Marca} {vehiculo.Modelo}. Las órdenes y facturas previas conservan su titular.",
            Confirmacion = "¿Transferir el vehículo al cliente seleccionado?"
        };
        return await Formulario(editor, async body =>
        {
            await Api.Send(HttpMethod.Patch, $"api/vehiculos/{id}/propietario", body, ct);
            return Exito("Se actualizó el propietario.", editor.Volver);
        }, ct);
    }

    // Pide a la API incorporar los códigos iniciales pendientes.
    [AcceptVerbs("GET", "POST"), Route("obd/inicializar"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Inicializar(CancellationToken ct)
    {
        var editor = new Editor("Inicializar catálogo OBD-II", "/registros/obd", "Inicializar catálogo", [])
        {
            Contexto = "La API incorporará los códigos genéricos que hagan falta."
        };
        return await Formulario(editor, async _ =>
        {
            var resultado = await Api.Send<JsonElement>(HttpMethod.Post, "api/obd/codigos/inicializar", null, ct);
            return Exito($"Códigos creados: {resultado.Texto("codigosCreados")}. Existentes: {resultado.Texto("codigosExistentes")}.", editor.Volver);
        }, ct);
    }

    // Define los datos editables y las opciones de cada módulo.
    private async Task<List<Campo>> Campos(string tipo, bool editar, JsonElement? ficha, CancellationToken ct)
    {
        switch (tipo)
        {
            case "clientes":
                var vinculo = User.IsInRole(Roles.Admin)
                    ? await selectores.Referencia("usuarioId", "Cuenta del portal", "usuarios", false, ct, ficha?.Texto("usuarioId"))
                    : new Campo("usuarioId", "ID de la cuenta del portal", "entero", false, "1",
                        Ayuda: "Si el cliente tiene una cuenta de acceso, indica su identificador.");
                return
                [
                    new("identificacion", "Identificación"),
                    new("nombre", "Nombre completo"),
                    new("telefono", "Teléfono", "tel", Patron: "[0-9]{8}", Ayuda: "Usa ocho dígitos."),
                    new("correo", "Correo electrónico", "email"),
                    new("direccion", "Dirección", "area", false),
                    vinculo
                ];
            case "vehiculos":
                List<Campo> vehiculo =
                [
                    new("placa", "Placa"),
                    new("marca", "Marca"),
                    new("modelo", "Modelo"),
                    new("anio", "Año", "entero", Min: "1950"),
                    new("color", "Color"),
                    new("combustible", "Combustible"),
                    new("vin", "VIN", Obligatorio: false),
                    new("kilometrajeActual", "Kilometraje actual", "entero", Min: "0")
                ];
                if (!editar)
                    vehiculo.Insert(0, await selectores.Referencia("clienteId", "Propietario", "clientes", true, ct));
                return vehiculo;
            case "usuarios":
                return
                [
                    new("nombre", "Nombre"),
                    new("correo", "Correo electrónico", "email"),
                    Campo.Elegir("rol", "Rol", Roles.Admin, Roles.Recepcion, Roles.Mecanico, Roles.Cliente),
                    new("contrasena", editar ? "Nueva contraseña" : "Contraseña", "password", !editar,
                        Ayuda: "Mínimo ocho caracteres y un dígito." + (editar ? " Déjala vacía para conservar la actual." : ""))
                ];
            case "obd":
                return
                [
                    new("codigo", "Código", Patron: "[PpBbCcUu][0-9]{4}", Ayuda: "Una letra P, B, C o U seguida de cuatro dígitos."),
                    new("descripcion", "Descripción", "area"),
                    new("sistema", "Sistema"),
                    new("causasProbables", "Causas probables", "area"),
                    Campo.Elegir("gravedad", "Gravedad", "Baja", "Media", "Alta")
                ];
            default:
                return
                [
                    new("nombre", "Nombre"),
                    Campo.Elegir("categoria", "Categoría", "Preventivo", "Correctivo"),
                    new("precioBase", "Precio base (₡)", "importe", Min: "0"),
                    new("intervaloKm", "Intervalo en kilómetros", "entero", false, "1"),
                    new("intervaloMeses", "Intervalo en meses", "entero", false, "1", Ayuda: "Los servicios preventivos requieren al menos un intervalo.")
                ];
        }
    }
}
