using System.Text.Json;
using PitStop.Web.Models;
using static PitStop.Web.Services.PitStopApi;

namespace PitStop.Web.Services;

// Prepara las opciones de los formularios con los registros que la API permite consultar.
public sealed class Selectores(PitStopApi api)
{
    // Filtra los registros que se pueden elegir y conserva una referencia ya asociada al editar.
    public async Task<Campo> Referencia(string clave, string titulo, string tipo, bool requerido,
        CancellationToken ct, string? conservar = null)
    {
        List<Opcion> opciones;
        if (tipo == "mecanicos")
        {
            var mecanicos = await api.Get<List<Mecanico>>("api/mecanicos", ct);
            opciones = mecanicos.Select(m => new Opcion(m.Id.ToString(), m.Nombre)).ToList();
        }
        else
        {
            var recurso = Recurso.De(tipo) ?? throw new ArgumentOutOfRangeException(nameof(tipo));
            var datos = tipo == "usuarios"
                ? await api.Get<List<JsonElement>>(recurso.Ruta, ct)
                : await api.Paginas<JsonElement>(p => Ruta(recurso.Ruta,
                    ("pagina", p), ("tamanoPagina", 100), ("activo", recurso.EsCatalogo ? null : true)), ct);

            opciones = datos.Where(d => (d.Activo() || d.Texto("id") == conservar) &&
                    (tipo != "usuarios" || d.Texto("rol") == Roles.Cliente))
                .Select(d => new Opcion(d.Texto("id"), tipo switch
                {
                    "vehiculos" => $"{d.Texto("placa")} · {d.Texto("marca")} {d.Texto("modelo")}",
                    "obd" => $"{d.Texto("codigo")} · {d.Texto("descripcion")}",
                    "clientes" => $"{d.Texto("nombre")} · {d.Texto("identificacion")}",
                    "usuarios" => $"{d.Texto("nombre")} · {d.Texto("correo")}",
                    _ => d.Texto("nombre")
                })).ToList();
        }

        if (!string.IsNullOrEmpty(conservar) && opciones.All(o => o.Valor != conservar))
            opciones.Add(new Opcion(conservar, $"Registro asociado #{conservar}"));
        return new Campo(clave, titulo, "select", requerido, Opciones: opciones, Id: true);
    }
}
