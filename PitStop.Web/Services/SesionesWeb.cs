using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using PitStop.Web.Models;

namespace PitStop.Web.Services;

// Vincula la identidad de la cookie con un token almacenado en la memoria del servidor.
public sealed class SesionesWeb(IMemoryCache cache, TimeProvider reloj)
{
    private const string ClaveSesion = "pitstop_sesion_web";

    public ClaimsPrincipal Crear(TokenApi token, string correo)
    {
        // El JWT proviene de la respuesta HTTPS de la API. El navegador solo recibe el identificador web.
        var identity = LeerIdentidad(token.Token, correo);
        if (token.FechaExpiracionUtc <= reloj.GetUtcNow())
            throw new ErrorApi(502, "La API devolvió una sesión vencida.");

        var key = Guid.NewGuid().ToString("N");
        cache.Set(key, new SesionWeb(token), new MemoryCacheEntryOptions
        {
            SlidingExpiration = TimeSpan.FromMinutes(65)
        });

        var claims = new Claim[]
        {
            new(ClaveSesion, key),
            new(ClaimTypes.NameIdentifier, identity.Id),
            new(ClaimTypes.Name, identity.Nombre),
            new(ClaimTypes.Role, identity.Rol)
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public SesionWeb? Buscar(ClaimsPrincipal? principal)
    {
        var key = principal?.FindFirstValue(ClaveSesion);
        if (key is not null && cache.TryGetValue<SesionWeb>(key, out var sesion) &&
            sesion is not null && sesion.Vence > reloj.GetUtcNow())
            return sesion;
        return null;
    }

    public void Quitar(ClaimsPrincipal principal)
    {
        if (principal.FindFirstValue(ClaveSesion) is string key)
            cache.Remove(key);
    }

    // Lee los datos de identidad del token que la API ya verificó.
    private static (string Id, string Nombre, string Rol) LeerIdentidad(string token, string correo)
    {
        try
        {
            var partes = token.Split('.');
            if (partes.Length == 3)
            {
                using var document = JsonDocument.Parse(WebEncoders.Base64UrlDecode(partes[1]));
                var datos = document.RootElement;
                var id = Texto(datos, "sub");
                var rol = Texto(datos, "role");
                var nombre = Texto(datos, "name") ?? Texto(datos, "unique_name") ?? correo;
                if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) &&
                    numero > 0 && rol is Roles.Admin or Roles.Recepcion or Roles.Mecanico or Roles.Cliente)
                    return (id!, nombre, rol);
            }
        }
        catch (Exception error) when (error is FormatException or ArgumentException or JsonException)
        {
            // La respuesta se rechaza abajo con el mismo mensaje de contrato.
        }
        throw new ErrorApi(502, "La respuesta de inicio de sesión no contiene una identidad válida.");
    }

    private static string? Texto(JsonElement datos, string propiedad) =>
        datos.ValueKind == JsonValueKind.Object && datos.TryGetProperty(propiedad, out var valor) &&
        valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
}

// Mantiene el token vigente y coordina el acceso concurrente durante la renovación y el cierre.
public sealed class SesionWeb(TokenApi token)
{
    private TokenApi actual = token;
    public string Token => Volatile.Read(ref actual).Token;
    public DateTimeOffset Vence => Volatile.Read(ref actual).FechaExpiracionUtc;
    public SemaphoreSlim Exclusivo { get; } = new(1, 1);
    public void Actualizar(TokenApi nuevo) => Volatile.Write(ref actual, nuevo);
}

// Marca acciones que pueden ejecutarse sin prolongar la sesión por actividad.
[AttributeUsage(AttributeTargets.Method)]
public sealed class SinRenovacionAttribute : Attribute;

// Renueva la sesión al atender actividad del usuario y reconoce las consultas automáticas.
public sealed class ActividadSesion(SesionesWeb sesiones, PitStopApi api) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var endpoint = http.GetEndpoint();
        var auto = endpoint?.Metadata.GetMetadata<SinRenovacionAttribute>() is not null ||
            http.Request.Headers["Sec-Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase) ||
            http.Request.Headers["Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase);

        if (!auto && http.User.Identity?.IsAuthenticated == true)
            await Renovar(http);

        await next();
    }

    // Serializa la rotación del token para las peticiones simultáneas de una sesión.
    public async Task Renovar(HttpContext http)
    {
        var sesion = sesiones.Buscar(http.User) ?? throw new ErrorApi(401, "La sesión venció.");
        var ct = http.RequestAborted;
        await sesion.Exclusivo.WaitAsync(ct);
        try
        {
            if (!ReferenceEquals(sesion, sesiones.Buscar(http.User)))
                throw new ErrorApi(401, "La sesión venció.");

            sesion.Actualizar(await api.Renovar(sesion.Token, ct));
        }
        finally
        {
            sesion.Exclusivo.Release();
        }
    }
}

// Traduce los errores de la API y de los formularios a respuestas que puede mostrar la web.
public sealed class ErroresMvc(SesionesWeb sesiones) : IAsyncExceptionFilter, IAlwaysRunResultFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        if (context.Exception is not ErrorApi error)
            return;

        var http = context.HttpContext;
        context.ExceptionHandled = true;
        var automatico = EsConsultaAutomatica(http);

        if (error.Status == 401)
        {
            sesiones.Quitar(http.User);
            await http.SignOutAsync();
            context.Result = automatico ? new UnauthorizedResult() :
                new RedirectToActionResult("Entrar", "Cuenta", new
                {
                    vencida = true
                });
        }
        else if (automatico)
        {
            context.Result = new StatusCodeResult(error.Status);
        }
        else
        {
            context.Result = MostrarAviso(context.ModelState, new Aviso(error.Status, error.Message));
        }
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is IAntiforgeryValidationFailedResult && !EsConsultaAutomatica(context.HttpContext))
            context.Result = MostrarAviso(context.ModelState, new Aviso(400,
                "El formulario perdió vigencia o no se pudo comprobar. Abre la pantalla de nuevo e intenta otra vez."));
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    private static bool EsConsultaAutomatica(HttpContext http) => http.Request.Path == "/portal/progreso" ||
        http.Request.Path == "/cuenta/actividad" || http.Request.Path == "/registros/opciones";

    private static ViewResult MostrarAviso(ModelStateDictionary modelState, Aviso aviso) => new()
    {
        ViewName = "Aviso",
        StatusCode = aviso.Codigo,
        ViewData = new ViewDataDictionary<Aviso>(new EmptyModelMetadataProvider(), modelState)
        {
            Model = aviso
        }
    };
}
