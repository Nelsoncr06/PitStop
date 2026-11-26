using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;
using PitStop.Datos.Repositorios;
using PitStop.LogicaNegocio.Administracion;
using PitStop.LogicaNegocio.Seguridad;

namespace PitStop.API.Administracion;

// se encarga de registrar los servicios de administración y seguridad, y de documentar la seguridad en OpenAPI.
// Se aplica en Program.cs mediante servicios.AgregarAdministracionM1() y opciones.DocumentarSeguridadM1().
// Separa la seguridad de administración de la seguridad de órdenes, para que puedan evolucionar independientemente.
public static class RegistroM1
{
    public static void AgregarAdministracionM1(this IServiceCollection servicios)
    {
        servicios.AddDataProtection();
        servicios.AddScoped<IAdministracionUsuariosRepositorio, AdministracionUsuariosRepositorio>();
        servicios.AddScoped<IConfiguracionTallerRepositorio, ConfiguracionTallerRepositorio>();
        servicios.AddScoped<ServicioAdministracion>();
        servicios.AddScoped<AccesoCuentaRepositorio>();
        servicios.AddScoped<ServicioAutenticacion>();
        servicios.Replace(ServiceDescriptor.Scoped<IServicioAutenticacion, ServicioLoginCoordinado>());
    }
    // Documenta la seguridad de administración en OpenAPI, para que los clientes puedan autenticarse y obtener un token JWT.
    // Se aplica en Program.cs mediante opciones.DocumentarSeguridadM1().
    public static void DocumentarSeguridadM1(OpenApiOptions opciones)
    {
        opciones.AddDocumentTransformer((documento, contexto, ct) =>
        {
            documento.Components ??= new OpenApiComponents();
            documento.Components.SecuritySchemes ??= new System.Collections.Generic.Dictionary<string, IOpenApiSecurityScheme>();
            documento.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
            };
            return Task.CompletedTask;
        });
        opciones.AddOperationTransformer((operacion, contexto, ct) =>
        {
            bool anonima = contexto.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any();
            if (!anonima)
            {
                operacion.Security ??= [];
                operacion.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", contexto.Document)] = []
                });
            }
            return Task.CompletedTask;
        });
    }
}
