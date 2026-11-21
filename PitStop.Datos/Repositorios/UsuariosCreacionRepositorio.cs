using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Entidades.Modelos;

// Registra cuentas de PitStop y les asigna su rol.
namespace PitStop.Datos.Repositorios;

public sealed class UsuariosCreacionRepositorio(PitStopDbContext contexto, UserManager<Usuario> usuarios,
    RoleManager<IdentityRole<int>> roles, TimeProvider reloj) : IUsuariosCreacionRepositorio
{
    // Crea la cuenta mediante Identity y registra el alta en la bitácora.
    public async Task<ResultadoCreacionUsuario> CrearAsync(CrearUsuarioSolicitud solicitud, int administradorId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await EscrituraAdministrativa.EjecutarAsync(contexto, administradorId, async () =>
            {
                // Verifica el rol solicitado y comprueba si el correo ya está registrado.
                if (solicitud.Rol is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
                    return ResultadoCreacionUsuario.Invalido("El rol no es válido.");
                if (!await roles.RoleExistsAsync(solicitud.Rol))
                    throw new InvalidOperationException("Falta inicializar un rol de PitStop.");
                if (await usuarios.FindByEmailAsync(solicitud.Correo) is not null)
                    return ResultadoCreacionUsuario.Duplicado();

                var usuario = new Usuario
                {
                    Nombre = solicitud.Nombre,
                    Email = solicitud.Correo,
                    UserName = solicitud.Correo,
                    Activo = true,
                    LockoutEnabled = true
                };
                // Traduce los errores de validación de Identity a resultados de creación.
                var alta = await usuarios.CreateAsync(usuario, solicitud.Contrasena);
                if (!alta.Succeeded)
                {
                    var codigos = alta.Errors.Select(e => e.Code).ToArray();
                    if (codigos.Any(c => c is "DuplicateEmail" or "DuplicateUserName"))
                        return ResultadoCreacionUsuario.Duplicado();
                    if (codigos.Length > 0 && codigos.All(c => c.StartsWith("Password", StringComparison.Ordinal)))
                        return ResultadoCreacionUsuario.Invalido("La contraseña no cumple la política de PitStop.");
                    if (codigos.Any(c => c is "InvalidEmail" or "InvalidUserName"))
                        return ResultadoCreacionUsuario.Invalido("El correo no es válido para la cuenta.");
                    throw new InvalidOperationException("Identity no pudo crear la cuenta.");
                }

                // Asigna el rol y registra quién creó la cuenta.
                cancellationToken.ThrowIfCancellationRequested();
                if (!(await usuarios.AddToRoleAsync(usuario, solicitud.Rol)).Succeeded)
                    throw new InvalidOperationException("Identity no pudo asignar el rol de la cuenta.");
                contexto.Bitacoras.Add(new Bitacora
                {
                    UsuarioId = administradorId,
                    Accion = "Crear usuario",
                    Entidad = "Usuario",
                    EntidadId = usuario.Id,
                    Detalle = "Alta de cuenta y asignación de rol.",
                    Fecha = reloj.GetUtcNow().UtcDateTime
                });
                return ResultadoCreacionUsuario.Creado(new UsuarioConsulta
                {
                    Id = usuario.Id,
                    Nombre = usuario.Nombre,
                    Correo = usuario.Email!,
                    Rol = solicitud.Rol,
                    Activo = true
                });
            }, cancellationToken);
        }
        catch (ErrorAdministracion error) when (error.Motivo == MotivoAdministracion.SinPermiso)
        {
            return ResultadoCreacionUsuario.NoAutorizado();
        }
        // Confirma si el conflicto de base de datos corresponde al correo solicitado.
        catch (DbUpdateException error) when (EscrituraAdministrativa.EsDuplicado(error))
        {
            string? normalizado = usuarios.NormalizeEmail(solicitud.Correo);
            if (await contexto.Users.AnyAsync(u => u.NormalizedEmail == normalizado, cancellationToken))
                return ResultadoCreacionUsuario.Duplicado();
            throw;
        }
    }
}
