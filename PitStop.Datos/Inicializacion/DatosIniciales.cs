using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.Modelos;

// Prepara los roles, las configuraciones iniciales y la primera cuenta administradora de PitStop.
namespace PitStop.Datos.Inicializacion
{
    /// <summary>
    /// Inicialización explícita de roles, parámetros y administrador inicial.
    /// No se ejecuta automáticamente al iniciar el servidor HTTP.
    /// </summary>
    public static class DatosIniciales
    {
        public static async Task<(int RolesCreados, int ConfiguracionesCreadas)> EjecutarAsync(
            PitStopDbContext contexto,
            RoleManager<IdentityRole<int>> gestorRoles)
        {
            // Comprueba la conexión y el estado de las migraciones antes de escribir datos.
            await VerificarBaseDeDatosAsync(contexto);

            // Los gestores de Identity comparten el contexto del mismo ámbito de DI.
            // Si alguna operación falla, DisposeAsync revierte la transacción completa.
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            await AdquirirBloqueoAsync(contexto);

            int rolesCreados = 0;
            int configuracionesCreadas = 0;

            // Nombres de rol según la documentación técnica.
            string[] roles = { "Administrador", "Recepcionista", "Mecánico", "Cliente" };

            // Omite los roles existentes para que el comando se pueda ejecutar varias veces.
            foreach (var nombreRol in roles)
            {
                if (await gestorRoles.RoleExistsAsync(nombreRol))
                {
                    continue;
                }

                // Identity genera el nombre normalizado y valida la creación del rol.
                var resultado = await gestorRoles.CreateAsync(new IdentityRole<int>(nombreRol));
                ComprobarResultado(resultado, $"No se pudo crear el rol {nombreRol}");
                rolesCreados++;
            }

            // Las claves son una convención de implementación para Configuracion.
            // 13 es el valor inicial de demostración tomado de la documentación técnica.
            // Los umbrales 500 km y 15 días corresponden a RN-14.
            var configuraciones = new[]
            {
                new Configuracion
                {
                    Clave = "IVA_PORCENTAJE",
                    Valor = "13",
                    Descripcion = "Porcentaje inicial de IVA para demostración; configurable entre 0 y 100."
                },
                new Configuracion
                {
                    Clave = "ALERTA_UMBRAL_KM",
                    Valor = "500",
                    Descripcion = "Kilómetros restantes para mostrar una alerta de mantenimiento próximo."
                },
                new Configuracion
                {
                    Clave = "ALERTA_UMBRAL_DIAS",
                    Valor = "15",
                    Descripcion = "Días restantes para mostrar una alerta de mantenimiento próximo."
                }
            };

            foreach (var configuracion in configuraciones)
            {
                bool existe = await contexto.Configuraciones
                    .AnyAsync(actual => actual.Clave == configuracion.Clave);

                // Una nueva ejecución conserva cualquier valor configurado previamente.
                if (existe)
                {
                    continue;
                }

                contexto.Configuraciones.Add(configuracion);
                configuracionesCreadas++;
            }

            // Guarda los parámetros nuevos y confirma los cambios en la misma transacción.
            await contexto.SaveChangesAsync();
            await transaccion.CommitAsync();

            return (rolesCreados, configuracionesCreadas);
        }

        /// <summary>
        /// Crea la primera cuenta administradora usando Identity.
        /// Devuelve false si esa cuenta ya existe y sigue activa con su único rol Administrador.
        /// No restablece contraseñas ni convierte otras cuentas en administradoras.
        /// </summary>
        public static async Task<bool> CrearAdministradorAsync(
            PitStopDbContext contexto,
            UserManager<Usuario> gestorUsuarios,
            RoleManager<IdentityRole<int>> gestorRoles,
            string nombre,
            string correo,
            string? contrasena)
        {
            await VerificarBaseDeDatosAsync(contexto);

            // Quita los espacios de los extremos del nombre y del correo.
            nombre = nombre.Trim();
            correo = correo.Trim();

            if (string.IsNullOrWhiteSpace(nombre) || string.IsNullOrWhiteSpace(correo))
            {
                throw new InvalidOperationException(
                    "Configura AdministradorInicial:Nombre y AdministradorInicial:Correo "
                    + "en los secretos de usuario de PitStop.API.");
            }

            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            await AdquirirBloqueoAsync(contexto);

            const string rolAdministrador = "Administrador";

            if (!await gestorRoles.RoleExistsAsync(rolAdministrador))
            {
                throw new InvalidOperationException(
                    "Falta el rol Administrador. Ejecuta primero --inicializar-datos.");
            }

            // Si ya existe una cuenta con ese correo, verifica que cumpla los requisitos del administrador inicial.
            var existente = await gestorUsuarios.FindByEmailAsync(correo);
            if (existente is not null)
            {
                var rolesExistentes = await gestorUsuarios.GetRolesAsync(existente);
                bool tieneRolCorrecto = rolesExistentes.Count == 1
                    && string.Equals(
                        rolesExistentes[0],
                        rolAdministrador,
                        StringComparison.OrdinalIgnoreCase);

                if (!existente.Activo
                    || !tieneRolCorrecto
                    || !await gestorUsuarios.HasPasswordAsync(existente))
                {
                    throw new InvalidOperationException(
                        "El correo configurado pertenece a una cuenta que no es un administrador "
                        + "activo con contraseña y un único rol Administrador. No se modificó la cuenta.");
                }

                // No cambiar nombre, contraseña, roles ni estado de una cuenta existente.
                // No se necesita conservar la contraseña en la configuración para esta verificación.
                await transaccion.CommitAsync();
                return false;
            }

            // Este comando prepara la primera cuenta. La gestión posterior corresponde a RF-02.
            var administradores = await gestorUsuarios.GetUsersInRoleAsync(rolAdministrador);
            if (administradores.Count > 0)
            {
                throw new InvalidOperationException(
                    "Ya existe un administrador con otro correo. Este comando solo crea "
                    + "la primera cuenta; revisa AdministradorInicial:Correo.");
            }

            // La contraseña solo se exige cuando se va a crear la cuenta.
            if (string.IsNullOrWhiteSpace(contrasena))
            {
                throw new InvalidOperationException(
                    "Configura AdministradorInicial:Contrasena en los secretos de usuario de PitStop.API. "
                    + "Debe tener al menos 8 caracteres, con letras y números.");
            }

            var usuario = new Usuario
            {
                Nombre = nombre,
                UserName = correo,
                Email = correo,
                Activo = true,
                EmailConfirmed = false,
                LockoutEnabled = true
            };

            // UserManager valida la política y genera el hash. No alterar ni recortar la contraseña.
            var creacion = await gestorUsuarios.CreateAsync(usuario, contrasena);
            ComprobarResultado(creacion, "No se pudo crear el administrador inicial");

            var asignacion = await gestorUsuarios.AddToRoleAsync(usuario, rolAdministrador);
            ComprobarResultado(asignacion, "No se pudo asignar el rol Administrador");

            // La cuenta y su rol se confirman juntos; cualquier fallo revierte ambos.
            await transaccion.CommitAsync();
            return true;
        }

        // Verifica el destino y la preparación de la base antes de inicializarla.
        private static async Task VerificarBaseDeDatosAsync(PitStopDbContext contexto)
        {
            var nombreBase = contexto.Database.GetDbConnection().Database;
            string[] basesDelSistema = { "master", "model", "msdb", "tempdb" };

            if (string.IsNullOrWhiteSpace(nombreBase)
                || basesDelSistema.Contains(nombreBase, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "La conexión debe apuntar a una base de PitStop, no a una base del sistema.");
            }

            if (!await contexto.Database.CanConnectAsync())
            {
                throw new InvalidOperationException(
                    "No se pudo conectar a la base de datos. Comprueba la conexión y la migración aplicada.");
            }

            // Comprueba si hay cambios en el modelo que aún requieren una migración.
            if (contexto.Database.HasPendingModelChanges())
            {
                throw new InvalidOperationException(
                    "El modelo difiere de la última migración. Revisa esa diferencia antes de inicializar datos.");
            }

            // Comprueba si hay migraciones existentes que aún faltan por aplicar en esta base.
            var migracionesPendientes = await contexto.Database.GetPendingMigrationsAsync();
            if (migracionesPendientes.Any())
            {
                throw new InvalidOperationException(
                    "Hay migraciones pendientes en esta base. Aplícalas antes de inicializar datos.");
            }
        }

        private static async Task AdquirirBloqueoAsync(PitStopDbContext contexto)
        {
            // Debe llamarse dentro de la transacción de cada inicializador.
            // El mismo bloqueo serializa ambos comandos y se libera al confirmar o revertir.
            await contexto.Database.ExecuteSqlRawAsync("""
                DECLARE @resultado int;
                EXEC @resultado = sys.sp_getapplock
                    @Resource = N'PitStop.DatosIniciales',
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 10000;
                IF @resultado < 0
                    THROW 51010, N'No se pudo obtener el bloqueo de inicialización. Inténtalo de nuevo.', 1;
                """);
        }

        // Incluye los mensajes de Identity en la excepción que interrumpe la inicialización.
        private static void ComprobarResultado(IdentityResult resultado, string mensaje)
        {
            if (!resultado.Succeeded)
            {
                var errores = string.Join("; ", resultado.Errors.Select(error => error.Description));
                throw new InvalidOperationException($"{mensaje}: {errores}");
            }
        }
    }
}