using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Datos.Inicializacion;
using PitStop.Entidades.Modelos;
using PitStop.LogicaNegocio.Seguridad;
using PitStop.Datos.Repositorios;
using PitStop.LogicaNegocio.Usuarios;
using PitStop.API.Seguridad;
using PitStop.API.Administracion;
using PitStop.LogicaNegocio.Clientes;
using PitStop.LogicaNegocio.Vehiculos;
using PitStop.LogicaNegocio.Catalogos;
using PitStop.LogicaNegocio.Ordenes;


// Retirar nuestras opciones antes de que ASP.NET Core procese sus argumentos.
const string opcionInicializacion = "--inicializar-datos";
const string opcionAdministrador = "--crear-admin";
const string opcionCuentasDemo = "--crear-cuentas-demo";

bool inicializarDatos = args.Contains(opcionInicializacion, StringComparer.OrdinalIgnoreCase);
bool crearAdministrador = args.Contains(opcionAdministrador, StringComparer.OrdinalIgnoreCase);
bool crearCuentasDemo = args.Contains(opcionCuentasDemo, StringComparer.OrdinalIgnoreCase);

if (new[] { inicializarDatos, crearAdministrador, crearCuentasDemo }.Count(valor => valor) > 1)
{
    Console.Error.WriteLine(
        "Ejecuta --inicializar-datos, --crear-admin y --crear-cuentas-demo por separado.");
    Environment.ExitCode = 1;
    return;
}

var argumentosWeb = args
    .Where(argumento =>
        !string.Equals(argumento, opcionInicializacion, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(argumento, opcionAdministrador, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(argumento, opcionCuentasDemo, StringComparison.OrdinalIgnoreCase))
    .ToArray();

var builder = WebApplication.CreateBuilder(argumentosWeb);

// Cargar la conexión desde la configuración (User Secrets en desarrollo).
var cadenaConexion = builder.Configuration
    .GetConnectionString("PitStopConnection")
    ?? throw new InvalidOperationException("No se encontró la conexión PitStopConnection.");

builder.Services.AddDbContext<PitStopDbContext>(opciones =>
    opciones.UseSqlServer(cadenaConexion));

// Identity administra las cuentas y sus hashes.
// La autenticación JWT y las políticas de acceso se implementarán en F3.
builder.Services
    .AddIdentityCore<Usuario>(opciones =>
    {
        // Coincidir con las tablas y las longitudes de la migración ya aplicada.
        opciones.Stores.SchemaVersion = IdentitySchemaVersions.Version1;
        opciones.Stores.MaxLengthForKeys = 128;

        opciones.User.RequireUniqueEmail = true;

        // RF-02: mínimo 8 caracteres con letras y números.
        // ValidadorContrasena permite cualquier combinación de mayúsculas/minúsculas.
        opciones.Password.RequiredLength = 8;
        opciones.Password.RequireDigit = true;
        opciones.Password.RequireLowercase = false;
        opciones.Password.RequireUppercase = false;
        opciones.Password.RequireNonAlphanumeric = false;
        opciones.Password.RequiredUniqueChars = 1;

        // RF-01: parámetros para el bloqueo del futuro inicio de sesión.
        // El endpoint de acceso deberá contar los fallos y comprobar el bloqueo.
        opciones.Lockout.AllowedForNewUsers = true;
        opciones.Lockout.MaxFailedAccessAttempts = 5;
        opciones.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddRoles<IdentityRole<int>>()
    .AddEntityFrameworkStores<PitStopDbContext>()
    .AddPasswordValidator<ValidadorContrasena>()
    .AddDefaultTokenProviders();

// Reloj sustituible para probar la expiración de las sesiones.
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

// Persistencia y reglas de sesiones.
builder.Services.AddScoped<ISesionesRepositorio, SesionesRepositorio>();
builder.Services.AddScoped<IServicioSesiones, ServicioSesiones>();

builder.Services
    .AddOptions<OpcionesJwt>()
    .Bind(builder.Configuration.GetSection(OpcionesJwt.Seccion))
    .ValidateDataAnnotations()
    .Validate(
        opciones => opciones.TieneClaveValida(),
        "Jwt:ClaveBase64 debe contener una clave Base64 de al menos 32 bytes.")
    .ValidateOnStart();

builder.Services.AddScoped<IEmisorToken, EmisorTokenJwt>(); //token JWT para la autenticación de PitStop

builder.Services.AddControllers();
builder.Services.AddOpenApi(RegistroM1.DocumentarSeguridadM1);
// Agregar el servicio de autenticación para inyectarlo en AuthController.
builder.Services.AddScoped<IServicioAutenticacion, ServicioAutenticacion>();
builder.Services.AgregarSeguridadJwt(); //configuración de seguridad JWT para la autenticación de PitStop
builder.Services.AddScoped<IServicioRenovacionSesion, ServicioRenovacionSesion>();//servicio de renovación de sesión para la autenticación de PitStop

builder.Services.AddScoped<IUsuariosConsultaRepositorio, UsuariosConsultaRepositorio>();//servicio de consulta de usuarios para la autenticación de PitStop
builder.Services.AddScoped<IServicioUsuariosConsulta, ServicioUsuariosConsulta>();//servicio de consulta de usuarios para la autenticación de PitStop

builder.Services.AddScoped<IUsuariosCreacionRepositorio, UsuariosCreacionRepositorio>();//servicio de creación de usuarios para la autenticación de PitStop
builder.Services.AddScoped<IServicioCreacionUsuarios, ServicioCreacionUsuarios>();

// Registrar la administración de M1 después de los servicios anteriores.
builder.Services.AgregarAdministracionM1();

builder.Services.AddScoped<IClientesCreacionRepositorio, ClientesCreacionRepositorio>();//servicio de creación de clientes para la autenticación de PitStop
builder.Services.AddScoped<IServicioCreacionClientes, ServicioCreacionClientes>();

builder.Services.AddScoped<IClientesConsultaRepositorio, ClientesConsultaRepositorio>();//servicio de consulta de clientes para la autenticación de PitStop
builder.Services.AddScoped<IServicioConsultaClientes, ServicioConsultaClientes>();
builder.Services.AddScoped<IClientesEdicionRepositorio, ClientesEdicionRepositorio>();
builder.Services.AddScoped<IServicioEdicionClientes, ServicioEdicionClientes>();//servicio de edición de clientes para la autenticación de PitStop

builder.Services.AddScoped<IVehiculosRepositorio, VehiculosRepositorio>();
builder.Services.AddScoped<IServicioVehiculos, ServicioVehiculos>();//servicio de vehículos para la autenticación de PitStop

builder.Services.AddScoped<ICatalogosRepositorio, CatalogosRepositorio>();//servicio de catálogos para la autenticación de PitStop
builder.Services.AddScoped<IServicioCatalogos, ServicioCatalogos>();

builder.Services.AddScoped<IOrdenesRepositorio, OrdenesRepositorio>();
builder.Services.AddScoped<IServicioOrdenes, ServicioOrdenes>();

builder.Services.AddScoped<PitStop.Datos.Repositorios.AlertasRepositorio>(); //servicio de alertas para la autenticación de PitStop
builder.Services.AddScoped<PitStop.LogicaNegocio.Mantenimiento.ServicioAlertas>();
builder.Services.AddHostedService<PitStop.API.Mantenimiento.CalculoDiarioAlertas>();//servicio de cálculo diario de alertas para la autenticación de PitStop

builder.Services.AddScoped<PitStop.Datos.Repositorios.FacturasRepositorio>();//servicio de facturas para la autenticación de PitStop
builder.Services.AddScoped<PitStop.LogicaNegocio.Facturacion.ServicioFacturacion>();
builder.Services.AddScoped<PitStop.API.Facturacion.CorreoFacturas>();
builder.Services.AddHostedService<PitStop.API.Facturacion.ProcesadorCorreoFacturas>();//funcionalidad de facturación para la autenticación de PitStop

builder.Services.AddScoped<PitStop.Datos.Repositorios.ReportesRepositorio>();//acceso a datos de reportes
builder.Services.AddScoped<PitStop.LogicaNegocio.Reportes.ServicioReportes>();//reportes básicos del taller (M8)

builder.Services.AddScoped<PitStop.LogicaNegocio.Usuarios.ServicioMecanicosConsulta>();//servicio de consulta de mecánicos para la autenticación de PitStop

await using var app = builder.Build();

// Estos modos inicializan datos y terminan. No inician el servidor HTTP.
if (inicializarDatos || crearAdministrador || crearCuentasDemo)
{
    try
    {
        if (crearCuentasDemo && !app.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Las cuentas de demostración se crean únicamente en el entorno Development.");
        }

        await using var alcance = app.Services.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<PitStopDbContext>();
        var gestorRoles = alcance.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();

        Console.WriteLine($"Base de datos: {contexto.Database.GetDbConnection().Database}");

        if (inicializarDatos)
        {
            var resultado = await DatosIniciales.EjecutarAsync(contexto, gestorRoles);

            Console.WriteLine("DATOS INICIALES VERIFICADOS CORRECTAMENTE");
            Console.WriteLine($"Roles creados: {resultado.RolesCreados}");
            Console.WriteLine($"Configuraciones creadas: {resultado.ConfiguracionesCreadas}");
        }
        else if (crearAdministrador)
        {
            var gestorUsuarios = alcance.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

            // En desarrollo se guardan en los secretos de usuario de PitStop.API.
            // Nunca escribir la contraseña ni su hash en la salida de consola.
            string nombre = builder.Configuration["AdministradorInicial:Nombre"] ?? string.Empty;
            string correo = builder.Configuration["AdministradorInicial:Correo"] ?? string.Empty;
            string? contrasena = builder.Configuration["AdministradorInicial:Contrasena"];

            bool creado = await DatosIniciales.CrearAdministradorAsync(
                contexto, gestorUsuarios, gestorRoles, nombre, correo, contrasena);

            Console.WriteLine(creado
                ? "ADMINISTRADOR INICIAL CREADO CORRECTAMENTE"
                : "ADMINISTRADOR INICIAL VERIFICADO: YA EXISTE");
            Console.WriteLine($"Administradores creados: {(creado ? 1 : 0)}");
        }
        else
        {
            var gestorUsuarios = alcance.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            string? contrasena = builder.Configuration["CuentasDemostracion:Contrasena"];

            var resultado = await CuentasDemostracion.EjecutarAsync(
                contexto, gestorUsuarios, gestorRoles, contrasena);

            Console.WriteLine("CUENTAS DE DEMOSTRACIÓN VERIFICADAS CORRECTAMENTE");
            Console.WriteLine($"Cuentas creadas: {resultado.Creadas}");
            Console.WriteLine($"Cuentas existentes verificadas: {resultado.ExistentesVerificadas}");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"No se completó la inicialización: {ex.Message}");
        Environment.ExitCode = 1;
    }

    return;
}

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(opciones =>
        opciones.SwaggerEndpoint("/openapi/v1.json", "PitStop v1"));
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await app.RunAsync();
