using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Comprueba la dirección de la API antes de registrar el cliente HTTP.
var url = builder.Configuration["PitStopApi:BaseUrl"];
if (!Uri.TryCreate(url?.TrimEnd('/') + "/", UriKind.Absolute, out var apiUrl) ||
    apiUrl.UserInfo.Length > 0 || apiUrl.Query.Length > 0 || apiUrl.Fragment.Length > 0 ||
    (apiUrl.Scheme != Uri.UriSchemeHttps &&
     !(builder.Environment.IsDevelopment() && apiUrl.IsLoopback && apiUrl.Scheme == Uri.UriSchemeHttp)))
{
    throw new InvalidOperationException("PitStopApi:BaseUrl debe ser una URL HTTPS válida.");
}

// El token y el bloqueo de renovación se comparten por sesión entre las peticiones MVC.
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<SesionesWeb>();
builder.Services.AddScoped<ActividadSesion>();
builder.Services.AddScoped<Selectores>();
builder.Services.AddScoped<ErroresMvc>();
// Cada solicitud saliente aporta su propio token. El cliente HTTP comparte las conexiones.
builder.Services.AddHttpClient<PitStopApi>(client =>
{
    client.BaseAddress = apiUrl;
    client.Timeout = TimeSpan.FromSeconds(35);
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
});

var securePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

// La cookie identifica la sesión local. Su vigencia efectiva depende del token guardado.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/cuenta/entrar";
        options.AccessDeniedPath = "/cuenta/acceso";
        options.Cookie.Name = "PitStop.Web";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = securePolicy;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.SlidingExpiration = false;
        options.Events.OnValidatePrincipal = async context =>
        {
            var sesiones = context.HttpContext.RequestServices.GetRequiredService<SesionesWeb>();
            if (sesiones.Buscar(context.Principal) is not null)
                return;

            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(context.Scheme.Name);
        };
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path == "/portal/progreso" || context.Request.Path == "/cuenta/actividad")
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else
                context.Response.Redirect(context.RedirectUri);

            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser().Build());

// Los formularios y las notificaciones de actividad usan el mismo mecanismo antifalsificación.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-PitStop-CSRF";
    options.Cookie.Name = "PitStop.Antiforgery";
    options.Cookie.SecurePolicy = securePolicy;
    options.Cookie.SameSite = SameSiteMode.Strict;
});
// Los filtros comunes traducen los errores de la API y registran la actividad humana.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.AddService<ErroresMvc>();
    options.Filters.AddService<ActividadSesion>();
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    options.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor(
        (valor, campo) => $"El valor «{valor}» de {campo} no es válido.");
    options.ModelBindingMessageProvider.SetNonPropertyAttemptedValueIsInvalidAccessor(
        valor => $"El valor «{valor}» no es válido.");
});

var app = builder.Build();
app.UseExceptionHandler("/cuenta/error");
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Los campos HTML envían números con punto decimal y los mensajes se muestran en español.
app.UseRequestLocalization(options =>
{
    options.DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture("en-US", "es-CR");
    options.SupportedCultures = [CultureInfo.GetCultureInfo("en-US")];
    options.SupportedUICultures = [CultureInfo.GetCultureInfo("es-CR")];
    options.RequestCultureProviders.Clear();
});
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self' data:; " +
        "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    await next();
});
// Los recursos estáticos pueden almacenarse en caché. Las respuestas con datos del taller son privadas.
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-cache, no-store";
    context.Response.Headers.Pragma = "no-cache";
    await next();
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
