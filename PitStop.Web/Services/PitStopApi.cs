using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using PitStop.Web.Models;

namespace PitStop.Web.Services;

// Envía las solicitudes REST con el token de la sesión web y convierte las respuestas a modelos de MVC.
public sealed class PitStopApi(HttpClient http, IHttpContextAccessor accessor, SesionesWeb sesiones, TimeProvider reloj,
    ILogger<PitStopApi> logger)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<T> Get<T>(string path, CancellationToken ct) => Send<T>(HttpMethod.Get, path, null, ct);

    // El panel y la pantalla de reportes envían el mismo par de fechas locales a la API.
    public Task<T> Reporte<T>(string nombre, DateOnly desde, DateOnly hasta, CancellationToken ct) =>
        Get<T>(Ruta($"api/reportes/{nombre}", ("fechaDesde", desde), ("fechaHasta", hasta)), ct);

    // Permite consultar una orden anterior aunque ya no se pueda abrir la ficha actual.
    public async Task<Vehiculo?> VehiculoVisible(int id, CancellationToken ct)
    {
        try
        {
            return await Get<Vehiculo>($"api/vehiculos/{id}", ct);
        }
        catch (ErrorApi error) when (error.Status is 403 or 404)
        {
            // Tras una transferencia, una orden histórica y la ficha actual pueden tener permisos diferentes.
            return null;
        }
    }

    public async Task<T> Send<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await Enviar(method, path, body, TokenActual(), ct);
        return await Leer<T>(response, ct);
    }

    public async Task Send(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await Enviar(method, path, body, TokenActual(), ct);
    }

    public async Task<TokenApi> Entrar(LoginForm form, CancellationToken ct)
    {
        using var response = await Enviar(HttpMethod.Post, "api/auth/login", form, null, ct);
        return await LeerSesion(response, ct);
    }

    // Verifica la sesión recién emitida antes de usarla en MVC.
    public async Task Comprobar(string token, CancellationToken ct)
    {
        try
        {
            using var response = await Enviar(HttpMethod.Get, "api/auth/sesion", null, token, ct);
            if (response.StatusCode != HttpStatusCode.NoContent)
                throw new ErrorApi(502, "La API devolvió una respuesta inesperada al comprobar la sesión.");
        }
        catch (ErrorApi error) when (error.Status is 401 or 403)
        {
            throw new ErrorApi(502, "La API no pudo confirmar la sesión recién iniciada. Intenta iniciar sesión de nuevo.");
        }
    }

    public async Task<TokenApi> Renovar(string token, CancellationToken ct)
    {
        using var response = await Enviar(HttpMethod.Post, "api/auth/renovar", null, token, ct);
        return await LeerSesion(response, ct);
    }

    public async Task Cerrar(string token, CancellationToken ct)
    {
        using var response = await Enviar(HttpMethod.Post, "api/auth/logout", null, token, ct);
    }

    // Comprueba el tipo de contenido del documento antes de habilitar la descarga.
    public async Task<byte[]> Pdf(int id, CancellationToken ct)
    {
        using var response = await Enviar(HttpMethod.Get, $"api/facturas/{id}/pdf", null, TokenActual(), ct);
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            throw new ErrorApi(502, "La API no devolvió un comprobante PDF válido.");

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (!bytes.AsSpan().StartsWith("%PDF-"u8))
            throw new ErrorApi(502, "La API no devolvió un comprobante PDF válido.");
        return bytes;
    }

    private string TokenActual() =>
        sesiones.Buscar(accessor.HttpContext?.User)?.Token
        ?? throw new ErrorApi(401, "La sesión venció. Inicia sesión de nuevo.");

    private async Task<TokenApi> LeerSesion(HttpResponseMessage response, CancellationToken ct)
    {
        var token = await Leer<TokenApi>(response, ct);
        if (string.IsNullOrWhiteSpace(token.Token) ||
            token.Token.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
            token.FechaExpiracionUtc <= reloj.GetUtcNow())
            throw new ErrorApi(502, "La API devolvió una sesión inválida. Intenta iniciar sesión de nuevo.");

        return token;
    }

    private async Task<HttpResponseMessage> Enviar(HttpMethod method, string path, object? body,
        string? token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/pdf", .5));
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Json);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        try
        {
            // ResponseContentRead aplica el mismo tiempo de espera a la descarga del cuerpo.
            var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return response;

            using (response)
            {
                if ((int)response.StatusCode is (>= 300 and < 400) or (>= 500))
                    logger.LogWarning("La API de PitStop en {Destino} respondió HTTP {Estado} a {Metodo}.",
                        http.BaseAddress?.Authority, (int)response.StatusCode, method.Method);
                throw await ErrorApi.Desde(response, ct);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Se agotó el tiempo de espera de {Metodo} hacia la API de PitStop en {Destino}.",
                method.Method, http.BaseAddress?.Authority);
            throw new ErrorApi(504, "La API tardó demasiado en responder. Consulta el estado antes de repetir una operación.");
        }
        catch (HttpRequestException error)
        {
            logger.LogWarning("Falló la conexión de {Metodo} hacia la API de PitStop en {Destino}. Tipo de error: {Tipo}.",
                method.Method, http.BaseAddress?.Authority, error.HttpRequestError);
            throw new ErrorApi(503, "La API de PitStop no está disponible en este momento. Consulta el estado antes de repetir una operación.");
        }
    }

    private static async Task<T> Leer<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                ?? throw new ErrorApi(502, "La API devolvió una respuesta vacía.");
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            throw new ErrorApi(502, "La respuesta de la API cambió o no tiene el formato esperado.");
        }
    }

    // Codifica los filtros y usa el formato ISO para las fechas del contrato.
    public static string Ruta(string path, params (string Clave, object? Valor)[] query)
    {
        var values = query.Where(x => x.Valor is not null && x.Valor is not "")
            .Select(x => KeyValuePair.Create<string, string?>(x.Clave, x.Valor switch
            {
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                bool flag => flag ? "true" : "false",
                _ => Convert.ToString(x.Valor, CultureInfo.InvariantCulture)
            }));
        return QueryHelpers.AddQueryString(path, values);
    }

    // Recorre las páginas autorizadas hasta la última página o una respuesta vacía.
    public async Task<List<T>> Paginas<T>(Func<int, string> ruta, CancellationToken ct)
    {
        var result = new List<T>();
        for (var numero = 1; ; numero++)
        {
            var pagina = await Get<Pagina<T>>(ruta(numero), ct);
            result.AddRange(pagina.Elementos);
            if (pagina.Elementos.Count == 0 || numero >= pagina.Ultima)
                return result;
        }
    }
}

// Conserva el estado HTTP y los errores por campo que las vistas pueden presentar al usuario.
public sealed class ErrorApi(int status, string mensaje, Dictionary<string, string[]>? campos = null)
    : Exception(mensaje)
{
    public int Status { get; } = status;
    public Dictionary<string, string[]> Campos { get; } = campos ?? [];
    public bool DeFormulario => Status is 400 or 404 or 409 or 422 or 429 || Status >= 500;

    // Conserva los mensajes de validación que la API puede mostrar en el formulario.
    public static async Task<ErrorApi> Desde(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var fallback = status switch
        {
            400 or 422 => "Revisa los datos enviados.",
            401 => "La sesión venció. Inicia sesión de nuevo.",
            403 => "Tu rol no tiene permiso para realizar esta operación.",
            404 => "El registro solicitado no está disponible.",
            409 => "El estado actual del registro impide realizar la operación.",
            429 => "Se alcanzó el límite de solicitudes. Intenta de nuevo más tarde.",
            503 => "La API de PitStop está temporalmente fuera de servicio. Consulta el estado antes de repetir una operación.",
            504 => "La API tardó demasiado en responder. Consulta el estado antes de repetir una operación.",
            _ => "La API no pudo completar la solicitud. Consulta el estado antes de repetir una operación."
        };

        if (status is not (400 or 404 or 409 or 422))
            return new ErrorApi(status is >= 400 and <= 599 ? status : 502, fallback);

        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Problema>(PitStopApi.Json, ct);
            return new ErrorApi(status, problem?.Detail ?? problem?.Title ?? fallback, problem?.Errors);
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            return new ErrorApi(status, fallback);
        }
    }

    // Lee el título, el detalle y los errores de validación de una respuesta Problem Details.
    private sealed record Problema(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}
