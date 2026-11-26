using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PitStop.API.Controllers;
using PitStop.Datos.Contexto;
using PitStop.Datos.Inicializacion;
using PitStop.Entidades.DTOs.Autenticacion;
using PitStop.Entidades.Modelos;

namespace PitStop.Pruebas.Administracion;

// Instancia real de la API con JWT, Identity, repositorios y las migraciones del proyecto.
// Todo el ciclo se ejecuta en un catálogo único de LocalDB generado por esta instancia.
public sealed class EntornoM1Sql : IDisposable
{
    private const string Instancia = @"(localdb)\MSSQLLocalDB";
    private readonly string _catalogo = "PitStop_M1_Test_" + Guid.NewGuid().ToString("N");
    private readonly string _conexion;
    private readonly WebApplicationFactory<AuthController> _fabrica;
    private readonly Lazy<Task> _inicio;
    private bool _propietario;
    internal FalloSqlAntesDeCommit Fallo { get; } = new();
    public string Clave { get; } = "M1a" + Convert.ToHexString(RandomNumberGenerator.GetBytes(18));
    public const string CorreoAdmin = "m1.admin@pitstop.example";
    public HttpClient Cliente { get; }
    public Task IniciarAsync() => _inicio.Value;

    public EntornoM1Sql()
    {
        _conexion = new SqlConnectionStringBuilder
        {
            DataSource = Instancia, InitialCatalog = _catalogo, IntegratedSecurity = true, TrustServerCertificate = true
        }.ConnectionString;
        _fabrica = new Fabrica(_conexion, Fallo);
        Cliente = _fabrica.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        _inicio = new Lazy<Task>(InicializarAsync);
    }

    private async Task InicializarAsync()
    {
        using var scope = _fabrica.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PitStopDbContext>();
        ComprobarDestino(db);
        if (await db.GetService<IRelationalDatabaseCreator>().ExistsAsync())
            throw new InvalidOperationException("El catálogo temporal ya existía. Se canceló la prueba.");
        await db.GetService<IRelationalDatabaseCreator>().CreateAsync();
        _propietario = true;
        await db.Database.MigrateAsync();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var usuarios = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        await DatosIniciales.EjecutarAsync(db, roles);
        await DatosIniciales.CrearAdministradorAsync(db, usuarios, roles, "Administración M1", CorreoAdmin, Clave);
    }

    private void ComprobarDestino(PitStopDbContext db)
    {
        var real = new SqlConnectionStringBuilder(db.Database.GetDbConnection().ConnectionString);
        if (real.DataSource != Instancia || real.InitialCatalog != _catalogo
            || !_catalogo.StartsWith("PitStop_M1_Test_", StringComparison.Ordinal))
            throw new InvalidOperationException("La conexión no es el catálogo temporal propio de esta ejecución.");
    }

    public async Task<T> LeerAsync<T>(Func<PitStopDbContext, Task<T>> leer)
    {
        using var scope = _fabrica.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PitStopDbContext>();
        ComprobarDestino(db);
        return await leer(db);
    }

    public async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, string? jwt = null)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta);
        if (cuerpo is not null) peticion.Content = JsonContent.Create(cuerpo);
        if (jwt is not null) peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return await Cliente.SendAsync(peticion);
    }

    public async Task<string> TokenAsync(string correo, string clave)
    {
        using var r = await EnviarAsync(HttpMethod.Post, "/api/auth/login", new { correo, contrasena = clave });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<TokenAcceso>())!.Token;
    }

    public void Dispose()
    {
        try
        {
            if (_propietario)
            {
                using var db = new PitStopDbContext(new DbContextOptionsBuilder<PitStopDbContext>().UseSqlServer(_conexion).Options);
                ComprobarDestino(db);
                db.Database.EnsureDeleted();
            }
        }
        finally { Cliente.Dispose(); _fabrica.Dispose(); }
    }

    private sealed class Fabrica(string conexion, FalloSqlAntesDeCommit fallo) : WebApplicationFactory<AuthController>
    {
        private readonly Dictionary<string, string?> _ajustes = new()
        {
            ["ConnectionStrings:PitStopConnection"] = conexion,
            ["Facturacion:ProcesarCorreos"] = "false",
            ["Jwt:Emisor"] = "PitStop.Test", ["Jwt:Destinatario"] = "PitStop.API.Test",
            ["Jwt:MinutosValidez"] = "60",
            ["Jwt:ClaveBase64"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        };

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // Program.cs lee la conexión antes de Build(). Entregarla también al crear el host,
            // sin tocar variables de entorno ni los secretos de la instalación de Visual Studio.
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(_ajustes));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(_ajustes));
            builder.ConfigureTestServices(s =>
            {
                s.RemoveAll<IDbContextOptionsConfiguration<PitStopDbContext>>();
                s.RemoveAll<DbContextOptions<PitStopDbContext>>();
                s.RemoveAll<PitStopDbContext>();
                s.AddScoped(_ => new FalloDeBitacora(fallo));
                s.AddDbContext<PitStopDbContext>((sp, o) => o.UseSqlServer(conexion)
                    .AddInterceptors(sp.GetRequiredService<FalloDeBitacora>()));
            });
        }
    }
}

internal sealed class FalloSqlAntesDeCommit
{
    private string? _accion;
    internal string? Accion
    {
        get => _accion;
        set
        {
            if (value is not null)
            {
                EntidadId = 0;
                BitacoraId = 0;
                BitacoraVisible = false;
                UsuarioYRolVisibles = false;
            }
            _accion = value;
        }
    }
    internal int EntidadId { get; set; }
    internal int BitacoraId { get; set; }
    internal bool BitacoraVisible { get; set; }
    internal bool UsuarioYRolVisibles { get; set; }
}

// El fallo se arma únicamente en el host de xUnit. Se produce DESPUÉS del INSERT de la bitácora,
// aún dentro de la transacción del repositorio. Una consulta desde otro contexto verifica el rollback.
internal sealed class FalloDeBitacora(FalloSqlAntesDeCommit fallo) : SaveChangesInterceptor
{
    private Bitacora? _objetivo;
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData evento,
        InterceptionResult<int> resultado, CancellationToken ct = default)
    {
        _objetivo = fallo.Accion is null ? null : evento.Context!.ChangeTracker.Entries<Bitacora>()
            .FirstOrDefault(e => e.State == EntityState.Added && e.Entity.Accion == fallo.Accion)?.Entity;
        return ValueTask.FromResult(resultado);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData evento, int resultado,
        CancellationToken ct = default)
    {
        if (_objetivo is null) return resultado;
        var db = (PitStopDbContext)evento.Context!;
        var fila = _objetivo;
        _objetivo = null;
        fallo.EntidadId = fila.EntidadId;
        fallo.BitacoraId = fila.Id;
        fallo.BitacoraVisible = await db.Bitacoras.AsNoTracking().AnyAsync(b => b.Id == fila.Id, ct);
        if (fila.Entidad == "Usuario")
            fallo.UsuarioYRolVisibles = await db.Users.AnyAsync(u => u.Id == fila.EntidadId, ct)
                && await db.UserRoles.AnyAsync(r => r.UserId == fila.EntidadId, ct);
        await db.Database.ExecuteSqlRawAsync(";THROW 51079, N'Fallo SQL de integración M1.', 1;", ct);
        return resultado;
    }
}
