using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Entidades.Modelos;

// Gestiona la edición y la inactivación de cuentas, la revocación de sesiones y el registro en bitácora.
namespace PitStop.Datos.Repositorios;

public sealed class AdministracionUsuariosRepositorio(
    PitStopDbContext db,
    UserManager<Usuario> usuarios,
    TimeProvider reloj) : IAdministracionUsuariosRepositorio
{
    public async Task<UsuarioConsulta> EditarAsync(
        int autorId,
        int usuarioId,
        EditarUsuarioSolicitud solicitud,
        CancellationToken ct)
    {
        try
        {
            return await EscrituraAdministrativa.EjecutarAsync(db, autorId, async () =>
            {
                var u = await CargarAsync(usuarioId, ct);
                var roles = await usuarios.GetRolesAsync(u);

                // La edición parte de una cuenta con un único rol reconocido por PitStop.
                if (roles.Count != 1
                    || roles[0] is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
                    throw new InvalidOperationException("La cuenta debe tener exactamente un rol de PitStop.");

                bool cambiaRol = roles[0] != solicitud.Rol;
                bool cambiaCorreo = u.Email != solicitud.Correo;
                bool cambiaClave = solicitud.Contrasena is not null
                    && !await usuarios.CheckPasswordAsync(u, solicitud.Contrasena);
                var campos = new List<string>();

                if (cambiaCorreo)
                {
                    // Busca el correo normalizado en otras cuentas y deja el nuevo correo sin confirmar.
                    var normalizado = usuarios.NormalizeEmail(solicitud.Correo);
                    if (await db.Users.AnyAsync(
                            otro => otro.Id != u.Id && otro.NormalizedEmail == normalizado,
                            ct))
                        throw CorreoDuplicado();

                    u.Email = solicitud.Correo;
                    u.UserName = solicitud.Correo;
                    u.EmailConfirmed = false;
                    campos.Add("correo");
                }

                if (u.Nombre != solicitud.Nombre)
                {
                    u.Nombre = solicitud.Nombre;
                    campos.Add("nombre");
                }

                if (campos.Count > 0)
                    Exigir(await usuarios.UpdateAsync(u)); // Identity normaliza correo y UserName juntos.

                if (cambiaRol)
                {
                    // Comprueba que el nuevo rol exista antes de sustituir el actual.
                    if (!await db.Roles.AnyAsync(r => r.Name == solicitud.Rol, ct))
                        throw new InvalidOperationException("Falta inicializar un rol de PitStop.");

                    Exigir(await usuarios.RemoveFromRoleAsync(u, roles[0]));
                    Exigir(await usuarios.AddToRoleAsync(u, solicitud.Rol));
                    campos.Add("rol");
                }

                if (cambiaClave)
                {
                    // Usa un token interno de Identity para aplicar la nueva contraseña.
                    var tokenInterno = await usuarios.GeneratePasswordResetTokenAsync(u);
                    Exigir(await usuarios.ResetPasswordAsync(u, tokenInterno, solicitud.Contrasena!));
                    campos.Add("contraseña");
                }

                // Los cambios de rol, contraseña o correo revocan las sesiones existentes.
                if (cambiaRol || cambiaClave || cambiaCorreo)
                    await RevocarSesionesAsync(u.Id, ct);

                // La bitácora guarda los nombres de los campos modificados.
                if (campos.Count > 0)
                    Registrar(
                        autorId,
                        u.Id,
                        "Editar usuario",
                        "Campos modificados: " + string.Join(", ", campos) + ".");

                return new UsuarioConsulta
                {
                    Id = u.Id,
                    Nombre = u.Nombre,
                    Correo = u.Email!,
                    Activo = u.Activo,
                    Rol = solicitud.Rol
                };
            }, ct);
        }
        catch (DbUpdateException error) when (EscrituraAdministrativa.EsDuplicado(error))
        {
            // Confirma si el duplicado corresponde al correo antes de devolver ese conflicto.
            string? normalizado = usuarios.NormalizeEmail(solicitud.Correo);
            if (await db.Users.AnyAsync(
                    u => u.Id != usuarioId && u.NormalizedEmail == normalizado,
                    ct))
                throw CorreoDuplicado();

            throw;
        }
    }

    public async Task InactivarAsync(int autorId, int usuarioId, CancellationToken ct)
    {
        await EscrituraAdministrativa.EjecutarAsync(db, autorId, async () =>
        {
            var u = await CargarAsync(usuarioId, ct);

            // Solo revoca sesiones y registra el cambio cuando la cuenta pasa de activa a inactiva.
            if (u.Activo)
            {
                u.Activo = false;
                Exigir(await usuarios.UpdateAsync(u));
                await RevocarSesionesAsync(u.Id, ct);
                Registrar(autorId, u.Id, "Inactivar usuario", "Cuenta inactivada.");
            }

            return u.Id;
        }, ct);
    }

    private async Task<Usuario> CargarAsync(int id, CancellationToken ct)
    {
        await AccesoCuentaRepositorio.BloquearCuentaAsync(db, id, ct);

        // JwtBearer puede haber cargado al propio administrador en este mismo contexto antes del bloqueo.
        var presente = db.Users.Local.FirstOrDefault(u => u.Id == id);
        if (presente is not null)
            await db.Entry(presente).ReloadAsync(ct);

        return await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "No se encontró el usuario.");
    }

    private Task<int> RevocarSesionesAsync(int id, CancellationToken ct)
    {
        // Aplica la misma fecha UTC a todas las sesiones de la cuenta que aún no están revocadas.
        DateTime? fecha = reloj.GetUtcNow().UtcDateTime;
        return db.SesionesUsuario
            .Where(s => s.UsuarioId == id && s.FechaRevocacionUtc == null)
            .ExecuteUpdateAsync(cambio => cambio.SetProperty(s => s.FechaRevocacionUtc, fecha), ct);
    }

    // Distingue al autor del cambio de la cuenta afectada en la bitácora.
    private void Registrar(int autorId, int id, string accion, string detalle) =>
        db.Bitacoras.Add(new Bitacora
        {
            UsuarioId = autorId,
            Entidad = "Usuario",
            EntidadId = id,
            Accion = accion,
            Detalle = detalle,
            Fecha = reloj.GetUtcNow().UtcDateTime
        });

    private static ErrorAdministracion CorreoDuplicado() =>
        new(MotivoAdministracion.Conflicto, "El correo ya está registrado.");

    // Traduce los errores conocidos de Identity a conflictos o errores de validación.
    private static void Exigir(IdentityResult resultado)
    {
        if (resultado.Succeeded)
            return;

        var codigos = resultado.Errors.Select(e => e.Code).ToArray();

        if (codigos.Any(c => c is "DuplicateEmail" or "DuplicateUserName"))
            throw CorreoDuplicado();

        if (codigos.Contains("ConcurrencyFailure"))
            throw new ErrorAdministracion(MotivoAdministracion.Conflicto, "La cuenta cambió. Vuelve a consultarla.");

        if (codigos.Any(c =>
                (c is "InvalidEmail" or "InvalidUserName")
                || c.StartsWith("Password", StringComparison.Ordinal)))
            throw new ErrorAdministracion(
                MotivoAdministracion.DatosInvalidos,
                "Verifica el correo y la política de contraseña.");

        throw new InvalidOperationException("Identity no pudo completar el cambio de usuario.");
    }
}