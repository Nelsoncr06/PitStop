using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.Modelos;

// Crea las cuentas de demostración de PitStop y verifica las que ya existen.
namespace PitStop.Datos.Inicializacion
{
    /// <summary>
    /// F2, plan página 8, pasos 5 y 6: cuentas sintéticas mediante Identity.
    /// No agrega campos ni tablas al modelo. No modifica cuentas existentes.
    /// </summary>
    public static class CuentasDemostracion
    {
        public static async Task<(int Creadas, int ExistentesVerificadas)> EjecutarAsync(
            PitStopDbContext contexto,
            UserManager<Usuario> gestorUsuarios,
            RoleManager<IdentityRole<int>> gestorRoles,
            string? contrasena)
        {
            // Limita la carga a las bases de datos permitidas para PitStop.
            string nombreBase = contexto.Database.GetDbConnection().Database;
            string[] basesPermitidas = { "PitStopDB", "PitStopDB_Pruebas" };

            if (!basesPermitidas.Contains(nombreBase, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Las cuentas de demostración solo se cargan en PitStopDB o PitStopDB_Pruebas.");
            }

            if (!await contexto.Database.CanConnectAsync())
            {
                throw new InvalidOperationException("No se pudo conectar a la base de datos.");
            }

            // Comprueba que el modelo coincida con las migraciones y que estén aplicadas.
            if (contexto.Database.HasPendingModelChanges()
                || (await contexto.Database.GetPendingMigrationsAsync()).Any())
            {
                throw new InvalidOperationException(
                    "Verifica el modelo y aplica las migraciones antes de crear las cuentas.");
            }

            // Nombres y correos ficticios: valores de prueba, no nuevos campos del modelo.
            // Los cuatro roles ya existen. El administrador no se modifica aquí.
            var perfiles = new (string Nombre, string Correo, string Rol)[]
            {
                ("Recepción de prueba", "recepcion.demo@pitstop.example", "Recepcionista"),
                ("Mecánico de prueba 1", "mecanico1.demo@pitstop.example", "Mecánico"),
                ("Mecánico de prueba 2", "mecanico2.demo@pitstop.example", "Mecánico"),
                ("Cliente de prueba 1", "cliente1.demo@pitstop.example", "Cliente"),
                ("Cliente de prueba 2", "cliente2.demo@pitstop.example", "Cliente")
            };

            await using var transaccion = await contexto.Database.BeginTransactionAsync();

            // Comparte el bloqueo de los inicializadores existentes.
            // SQL Server mantiene el bloqueo exclusivo hasta que termina la transacción.
            await contexto.Database.ExecuteSqlRawAsync("""
                DECLARE @resultado int;
                EXEC @resultado = sys.sp_getapplock
                    @Resource = N'PitStop.DatosIniciales',
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 10000;
                IF @resultado < 0
                    THROW 51010, N'No se pudo obtener el bloqueo de inicialización.', 1;
                """);

            // Verifica una sola vez cada rol requerido antes de procesar las cuentas.
            foreach (string rol in perfiles.Select(perfil => perfil.Rol).Distinct())
            {
                if (!await gestorRoles.RoleExistsAsync(rol))
                {
                    throw new InvalidOperationException(
                        $"Falta el rol {rol}. Ejecuta primero --inicializar-datos en esta base.");
                }
            }

            int creadas = 0;
            int existentesVerificadas = 0;

            foreach (var perfil in perfiles)
            {
                // Busca por correo para poder ejecutar la carga varias veces sin duplicar cuentas.
                var existente = await gestorUsuarios.FindByEmailAsync(perfil.Correo);
                if (existente is not null)
                {
                    var roles = await gestorUsuarios.GetRolesAsync(existente);
                    bool rolCorrecto = roles.Count == 1
                        && string.Equals(roles[0], perfil.Rol, StringComparison.Ordinal);

                    // Detiene la carga si la cuenta existente difiere del perfil esperado.
                    if (!existente.Activo
                        || !rolCorrecto
                        || !await gestorUsuarios.HasPasswordAsync(existente)
                        || !string.Equals(
                            existente.UserName,
                            perfil.Correo,
                            StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(existente.Nombre, perfil.Nombre, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"La cuenta {perfil.Correo} existe, pero no coincide con el perfil de prueba. "
                            + "No se modificó; revisa sus datos y su rol.");
                    }

                    // No cambia contraseña, nombre, rol, bloqueo ni estado.
                    existentesVerificadas++;
                    continue;
                }

                // La contraseña de demostración se requiere al crear una cuenta nueva.
                if (string.IsNullOrWhiteSpace(contrasena))
                {
                    throw new InvalidOperationException(
                        "Configura CuentasDemostracion:Contrasena en los secretos de usuario. "
                        + "Debe tener al menos 8 caracteres con letras y números.");
                }

                var usuario = new Usuario
                {
                    Nombre = perfil.Nombre,
                    UserName = perfil.Correo,
                    Email = perfil.Correo,
                    Activo = true,
                    EmailConfirmed = false,
                    LockoutEnabled = true
                };

                // Identity aplica los validadores registrados y genera el hash.
                ComprobarResultado(
                    await gestorUsuarios.CreateAsync(usuario, contrasena),
                    $"No se pudo crear {perfil.Correo}");

                ComprobarResultado(
                    await gestorUsuarios.AddToRoleAsync(usuario, perfil.Rol),
                    $"No se pudo asignar el rol de {perfil.Correo}");

                creadas++;
            }

            // Confirma juntas las cuentas nuevas y sus asignaciones de rol.
            await transaccion.CommitAsync();
            return (creadas, existentesVerificadas);
        }

        // Si Identity rechaza la operación, reúne los mensajes de error y detiene la carga.
        private static void ComprobarResultado(IdentityResult resultado, string mensaje)
        {
            if (!resultado.Succeeded)
            {
                string errores = string.Join("; ", resultado.Errors.Select(error => error.Description));
                throw new InvalidOperationException($"{mensaje}: {errores}");
            }
        }
    }
}