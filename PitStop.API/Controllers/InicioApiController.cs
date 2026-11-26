using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;

namespace PitStop.API.Controllers;

// Presenta la portada pública y los recursos visuales que utiliza.
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class InicioApiController(IWebHostEnvironment entorno) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "/")]
    public IActionResult Inicio() => Servir("index.html", "text/html; charset=utf-8");

    [AcceptVerbs("GET", "HEAD", Route = "/portada-api/{nombre}")]
    public IActionResult Recurso(string nombre) => nombre switch
    {
        "portada.css" => Servir(nombre, "text/css; charset=utf-8"),
        "portada.js" => Servir(nombre, "text/javascript; charset=utf-8"),
        "referencia.postman_collection.json" => Servir(nombre, "application/json; charset=utf-8"),
        "inter.woff2" => Servir(nombre, "font/woff2"),
        _ => NotFound()
    };

    private IActionResult Servir(string nombre, string tipoContenido)
    {
        var archivo = entorno.WebRootFileProvider.GetFileInfo($"portada-api/{nombre}");
        if (!archivo.Exists)
            return NotFound();

        return new FileStreamResult(archivo.CreateReadStream(), tipoContenido)
        {
            LastModified = archivo.LastModified
        };
    }
}
