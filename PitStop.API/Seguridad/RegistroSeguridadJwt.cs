using System;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

// Configura la autenticación JWT y la política de acceso predeterminada de PitStop.
namespace PitStop.API.Seguridad
{
    public static class RegistroSeguridadJwt
    {
        public static IServiceCollection AgregarSeguridadJwt(this IServiceCollection services)
        {
            // Registra el validador de sesiones y establece JWT Bearer como esquema predeterminado.
            services.AddScoped<ValidacionSesionJwt>();
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer();

            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<OpcionesJwt>>((opciones, configuracion) =>
                {
                    // Comprueba que estén configurados el emisor, el destinatario y la clave de firma.
                    var jwt = configuracion.Value;
                    if (string.IsNullOrWhiteSpace(jwt.Emisor)
                        || string.IsNullOrWhiteSpace(jwt.Destinatario)
                        || !jwt.TieneClaveValida())
                        throw new InvalidOperationException("La configuracion JWT no es valida.");

                    // Conserva los nombres originales de los datos del token, como sub, sid y role.
                    opciones.MapInboundClaims = false;

                    // Evita guardar el JWT en las propiedades de autenticación y enviar detalles de validación al cliente.
                    opciones.SaveToken = false;
                    opciones.IncludeErrorDetails = false;

                    // Comprueba la sesión de PitStop después de validar el JWT.
                    opciones.EventsType = typeof(ValidacionSesionJwt);
                    opciones.TokenValidationParameters = new TokenValidationParameters
                    {
                        // Exige una firma HMAC-SHA256 verificable con la clave configurada.
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Convert.FromBase64String(jwt.ClaveBase64)),
                        RequireSignedTokens = true,
                        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },

                        // Acepta únicamente el emisor y el destinatario configurados.
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Emisor,
                        ValidateAudience = true,
                        ValidAudience = jwt.Destinatario,

                        // Exige una fecha de vencimiento y valida la vigencia sin margen adicional de tiempo.
                        RequireExpirationTime = true,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero,

                        // Indica qué datos del JWT representan el nombre y el rol del usuario.
                        NameClaimType = "name",
                        RoleClaimType = "role"
                    };
                });

            services.AddAuthorization(opciones =>
            {
                // Exige autenticación en las rutas sin una política explícita, salvo las que permiten acceso anónimo.
                opciones.FallbackPolicy = new AuthorizationPolicyBuilder(
                        JwtBearerDefaults.AuthenticationScheme)
                    .RequireAuthenticatedUser()
                    .Build();
            });

            return services;
        }
    }
}