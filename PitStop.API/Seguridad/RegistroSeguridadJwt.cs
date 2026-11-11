using System;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace PitStop.API.Seguridad
{
    public static class RegistroSeguridadJwt
    {
        public static IServiceCollection AgregarSeguridadJwt(this IServiceCollection services)
        {
            services.AddScoped<ValidacionSesionJwt>();
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<OpcionesJwt>>((opciones, configuracion) =>
                {
                    var jwt = configuracion.Value;
                    if (string.IsNullOrWhiteSpace(jwt.Emisor)
                        || string.IsNullOrWhiteSpace(jwt.Destinatario)
                        || !jwt.TieneClaveValida())
                        throw new InvalidOperationException("La configuracion JWT no es valida.");

                    opciones.MapInboundClaims = false;
                    opciones.SaveToken = false;
                    opciones.IncludeErrorDetails = false;
                    opciones.EventsType = typeof(ValidacionSesionJwt);
                    opciones.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Convert.FromBase64String(jwt.ClaveBase64)),
                        RequireSignedTokens = true,
                        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Emisor,
                        ValidateAudience = true,
                        ValidAudience = jwt.Destinatario,
                        RequireExpirationTime = true,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero,
                        NameClaimType = "name",
                        RoleClaimType = "role"
                    };
                });

            services.AddAuthorization(opciones =>
            {
                opciones.FallbackPolicy = new AuthorizationPolicyBuilder(
                        JwtBearerDefaults.AuthenticationScheme)
                    .RequireAuthenticatedUser().Build();
            });
            return services;
        }
    }
}
