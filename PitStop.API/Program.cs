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

// Punto de entrada de PitStop.API. Configura los servicios, los modos de inicialización y el servidor HTTP.

// Opciones de consola propias de PitStop.
const string opcionInicializacion = "--inicializar-datos";
const string opcionAdministrador = "--crear-admin";
const string opcionCuentasDemo = "--crear-cuentas-demo";

bool inicializarDatos = args.Contains(opcionInicializacion, StringComparer.OrdinalIgnoreCase);
bool crearAdministrador = args.Contains(opcionAdministrador, StringComparer.OrdinalIgnoreCase);
bool crearCuentasDemo = args.Contains(opcionCuentasDemo, StringComparer.OrdinalIgnoreCase);

// Cada ejecución de consola admite un solo modo de inicialización.
if (new[] { inicializarDatos, crearAdministrador, crearCuentasDemo }.Count(valor => valor) > 1)
{
    Console.Error.WriteLine(
        "Ejecuta --inicializar-datos, --crear-admin y --crear-cuentas-demo por separado.");
    Environment.ExitCode = 1;
    return;
}

// Retira las opciones de PitStop antes de entregar los argumentos restantes a ASP.NET Core.
var argumentosWeb = args
    .Where(argumento =>
        !string.Equals(argumento, opcionInicializacion, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(argumento, opcionAdministrador, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(argumento, opcionCuentasDemo, StringComparison.OrdinalIgnoreCase))
    .ToArray();

var builder = WebApplication.CreateBuilder(argumentosWeb);

// Lee la cadena de conexión de la configuración. En desarrollo puede venir de User Secrets.
var cadenaConexion = builder.Configuration
    .GetConnectionString("PitStopConnection")
    ?? throw new InvalidOperationException("No se encontró la conexión PitStopConnection.");

builder.Services.AddDbContext<PitStopDbContext>(opciones =>
    opciones.UseSqlServer(cadenaConexion));

// Identity administra las cuentas, los roles y el almacenamiento de las contraseñas como hashes.
builder.Services
    .AddIdentityCore<Usuario>(opciones =>
    {
        // Usa la versión del esquema y las longitudes de clave de la migración aplicada.
        opciones.Stores.SchemaVersion = IdentitySchemaVersions.Version1;
        opciones.Stores.MaxLengthForKeys = 128;

        opciones.User.RequireUniqueEmail = true;

        // RF-02. La contraseña requiere al menos ocho caracteres e incluye letras y números.
        // ValidadorContrasena admite letras mayúsculas y minúsculas en cualquier combinación.
        opciones.Password.RequiredLength = 8;
        opciones.Password.RequireDigit = true;
        opciones.Password.RequireLowercase = false;
        opciones.Password.RequireUppercase = false;
        opciones.Password.RequireNonAlphanumeric = false;
        opciones.Password.RequiredUniqueChars = 1;

        // RF-01. Configura un bloqueo de diez minutos al alcanzar cinco intentos fallidos.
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

// Registra la persistencia y las reglas de vigencia de las sesiones.
builder.Services.AddScoped<ISesionesRepositorio, SesionesRepositorio>();
builder.Services.AddScoped<IServicioSesiones, ServicioSesiones>();

// Carga las opciones JWT y valida la configuración al iniciar el servidor.
builder.Services
    .AddOptions<OpcionesJwt>()
    .Bind(builder.Configuration.GetSection(OpcionesJwt.Seccion))
    .ValidateDataAnnotations()
    .Validate(
        opciones => opciones.TieneClaveValida(),
        "Jwt:ClaveBase64 debe contener una clave Base64 de al menos 32 bytes.")
    .ValidateOnStart();

// Registra el servicio que emite los JWT.
builder.Services.AddScoped<IEmisorToken, EmisorTokenJwt>();

// Registra los controladores y documenta la seguridad en OpenAPI.
builder.Services.AddControllers();
builder.Services.AddOpenApi(RegistroM1.DocumentarSeguridadM1);

// Registra el inicio y la renovación de sesiones, junto con la validación de JWT.
builder.Services.AddScoped<IServicioAutenticacion, ServicioAutenticacion>();
builder.Services.AgregarSeguridadJwt();
builder.Services.AddScoped<IServicioRenovacionSesion, ServicioRenovacionSesion>();

// Registra los servicios y repositorios de consulta y alta de usuarios.
builder.Services.AddScoped<IUsuariosConsultaRepositorio, UsuariosConsultaRepositorio>();
builder.Services.AddScoped<IServicioUsuariosConsulta, ServicioUsuariosConsulta>();

builder.Services.AddScoped<IUsuariosCreacionRepositorio, UsuariosCreacionRepositorio>();
builder.Services.AddScoped<IServicioCreacionUsuarios, ServicioCreacionUsuarios>();

// Completa el registro de los servicios administrativos de M1.
builder.Services.AgregarAdministracionM1();

// Registra el alta, la consulta y la edición de clientes.
builder.Services.AddScoped<IClientesCreacionRepositorio, ClientesCreacionRepositorio>();
builder.Services.AddScoped<IServicioCreacionClientes, ServicioCreacionClientes>();

builder.Services.AddScoped<IClientesConsultaRepositorio, ClientesConsultaRepositorio>();
builder.Services.AddScoped<IServicioConsultaClientes, ServicioConsultaClientes>();
builder.Services.AddScoped<IClientesEdicionRepositorio, ClientesEdicionRepositorio>();
builder.Services.AddScoped<IServicioEdicionClientes, ServicioEdicionClientes>();

// Registra los repositorios y servicios de vehículos, catálogos y órdenes de trabajo.
builder.Services.AddScoped<IVehiculosRepositorio, VehiculosRepositorio>();
builder.Services.AddScoped<IServicioVehiculos, ServicioVehiculos>();

builder.Services.AddScoped<ICatalogosRepositorio, CatalogosRepositorio>();
builder.Services.AddScoped<IServicioCatalogos, ServicioCatalogos>();

builder.Services.AddScoped<IOrdenesRepositorio, OrdenesRepositorio>();
builder.Services.AddScoped<IServicioOrdenes, ServicioOrdenes>();

// Registra las alertas de mantenimiento y su cálculo diario en segundo plano.
builder.Services.AddScoped<PitStop.Datos.Repositorios.AlertasRepositorio>();
builder.Services.AddScoped<PitStop.LogicaNegocio.Mantenimiento.ServicioAlertas>();
builder.Services.AddHostedService<PitStop.API.Mantenimiento.CalculoDiarioAlertas>();

// Registra la facturación, el envío SMTP y el servicio que procesa la cola de correo.
builder.Services.AddScoped<PitStop.Datos.Repositorios.FacturasRepositorio>();
builder.Services.AddScoped<PitStop.LogicaNegocio.Facturacion.ServicioFacturacion>();
builder.Services.AddScoped<PitStop.API.Facturacion.CorreoFacturas>();
builder.Services.AddHostedService<PitStop.API.Facturacion.ProcesadorCorreoFacturas>();

// Registra los reportes básicos del taller (M8).
builder.Services.AddScoped<PitStop.Datos.Repositorios.ReportesRepositorio>();
builder.Services.AddScoped<PitStop.LogicaNegocio.Reportes.ServicioReportes>();

// Registra el servicio de consulta de mecánicos.
builder.Services.AddScoped<PitStop.LogicaNegocio.Usuarios.ServicioMecanicosConsulta>();

await using var app = builder.Build();

// Los modos de inicialización ejecutan su tarea y terminan antes de iniciar el servidor HTTP.
if (inicializarDatos || crearAdministrador || crearCuentasDemo)
{
    try
    {
        if (crearCuentasDemo && !app.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Las cuentas de demostración se crean únicamente en el entorno Development.");
        }

        // Abre un ámbito para resolver el contexto y los gestores de Identity.
        await using var alcance = app.Services.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<PitStopDbContext>();
        var gestorRoles = alcance.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<int>>>();

        Console.WriteLine($"Base de datos: {contexto.Database.GetDbConnection().Database}");

        if (inicializarDatos)
        {
            // Crea o verifica los roles y las configuraciones iniciales.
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
                contexto,
                gestorUsuarios,
                gestorRoles,
                nombre,
                correo,
                contrasena);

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
                contexto,
                gestorUsuarios,
                gestorRoles,
                contrasena);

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

// Redirige las solicitudes HTTP a HTTPS.
app.UseHttpsRedirection();

// Habilita el documento OpenAPI y Swagger UI solo en desarrollo.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(opciones =>
        opciones.SwaggerEndpoint("/openapi/v1.json", "PitStop v1"));
}

// Identifica al usuario antes de evaluar los permisos de acceso.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await app.RunAsync();