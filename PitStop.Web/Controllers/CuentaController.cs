using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Models;
using PitStop.Web.Services;

namespace PitStop.Web.Controllers;

// Abre y cierra la sesión MVC a partir de las credenciales verificadas por la API.
[Route("cuenta")]
public sealed class CuentaController(PitStopApi api, SesionesWeb sesiones) : Controller
{
    // Conserva el destino local para después del inicio de sesión.
    [HttpGet("entrar"), AllowAnonymous, SinRenovacion]
    public IActionResult Entrar(string? returnUrl, bool vencida = false)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Inicio");

        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (vencida)
            ViewData["Info"] = "Tu sesión venció. Inicia sesión para continuar.";
        return View(new LoginForm());
    }

    // Comprueba el token con la API antes de emitir la cookie de la aplicación.
    [HttpPost("entrar"), AllowAnonymous, SinRenovacion]
    public async Task<IActionResult> Entrar(LoginForm form, string? returnUrl, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Inicio");

        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (ModelState.IsValid)
        {
            try
            {
                form.Correo = form.Correo.Trim();
                var token = await api.Entrar(form, ct);
                await api.Comprobar(token.Token, ct);
                var principal = sesiones.Crear(token, form.Correo);
                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
                return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Inicio");
            }
            catch (ErrorApi error)
            {
                var mensaje = error.Status is 400 or 401 or 403 or 423
                    ? "Credenciales incorrectas. Revisa el correo y la contraseña o intenta de nuevo más tarde."
                    : error.Message;
                ModelState.AddModelError("", mensaje);
                Response.StatusCode = error.Status;
            }
        }
        else
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
        form.Contrasena = "";
        return View(form);
    }

    // El filtro de actividad renueva la sesión cuando el usuario interactúa con el formulario.
    [HttpPost("actividad")]
    public IActionResult Actividad() => NoContent();

    // Retira la sesión local y solicita la revocación del token en la API.
    [HttpPost("salir"), SinRenovacion]
    public async Task<IActionResult> Salir()
    {
        var sesion = sesiones.Buscar(User);
        sesiones.Quitar(User);
        await HttpContext.SignOutAsync();
        if (sesion is not null)
        {
            // Una vez confirmado el cierre, revocamos también si el usuario cierra la pestaña.
            await sesion.Exclusivo.WaitAsync();
            try
            {
                await api.Cerrar(sesion.Token, CancellationToken.None);
            }
            catch (ErrorApi error) when (error.Status == 401) { /* La sesión ya venció en la API. */ }
            catch (ErrorApi) { TempData["Info"] = "Cerraste la sesión web. La API no confirmó el cierre remoto."; }
            finally { sesion.Exclusivo.Release(); }
        }
        return RedirectToAction(nameof(Entrar));
    }

    [HttpGet("acceso"), AllowAnonymous, SinRenovacion]
    public IActionResult Acceso()
    {
        Response.StatusCode = 403;
        return View("Aviso", new Aviso(403, "Tu cuenta no tiene permiso para abrir esta pantalla."));
    }

    [Route("error"), AllowAnonymous, SinRenovacion, IgnoreAntiforgeryToken]
    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View("Aviso", new Aviso(500, "No se pudo cargar la pantalla. Vuelve al panel e intenta de nuevo."));
    }
}
