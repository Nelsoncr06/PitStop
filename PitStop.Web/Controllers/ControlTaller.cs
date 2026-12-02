using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;

namespace PitStop.Web.Controllers;

// Comparte el procesamiento de formularios y los mensajes de resultado de las operaciones del taller.
public abstract class ControlTaller(PitStopApi api) : Controller
{
    protected PitStopApi Api { get; } = api;

    // GET presenta el mismo formulario que el POST devuelve si la API rechaza los datos.
    protected async Task<IActionResult> Formulario(Editor editor,
        Func<Dictionary<string, object?>, Task<IActionResult>> guardar, CancellationToken ct)
    {
        if (!HttpMethods.IsPost(Request.Method))
            return View("Editor", editor);

        var body = editor.Leer(await Request.ReadFormAsync(ct), ModelState);
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View("Editor", editor);
        }

        try
        {
            var resultado = await guardar(body);
            if (!ModelState.IsValid)
                Response.StatusCode = StatusCodes.Status400BadRequest;
            return resultado;
        }
        catch (ErrorApi error) when (error.DeFormulario)
        {
            editor.Anotar(error, ModelState);
            Response.StatusCode = error.Status;
            return View("Editor", editor);
        }
    }

    // Conserva el estado HTTP y agrega a la vista los mensajes devueltos por la API.
    protected void AnotarErrorFormulario(ErrorApi error)
    {
        Response.StatusCode = error.Status;
        ModelState.AddModelError("", error.Message);
        foreach (var mensaje in error.Campos.Values.SelectMany(mensajes => mensajes).Distinct())
            ModelState.AddModelError("", mensaje);
    }

    // Muestra la confirmación después de redirigir a una ruta local.
    protected IActionResult Exito(string mensaje, string destino)
    {
        TempData["Exito"] = mensaje;
        return LocalRedirect(destino);
    }
}
