using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.Modelos;

// Permite editar e inactivar fichas de clientes y registrar los cambios en la bitácora.
namespace PitStop.Datos.Repositorios;

public sealed class ClientesEdicionRepositorio(PitStopDbContext db, TimeProvider reloj)
    : IClientesEdicionRepositorio
{
    public async Task<ClienteConsulta> EditarAsync(
        int id,
        EditarClienteSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        try
        {
            return await EscribirAsync(autorId, async () =>
            {
                var c = await CargarAsync(id, ct);

                // Comprueba que ninguna otra ficha use la identificación solicitada.
                if (await db.Clientes.AnyAsync(x => x.Id != id && x.Identificacion == s.Identificacion, ct))
                    throw IdentificacionDuplicada();

                // Un vínculo histórico que se conserva admite editar la ficha aunque su cuenta se haya inactivado.
                if (s.UsuarioId != c.UsuarioId && s.UsuarioId is int usuarioId)
                {
                    // Una cuenta nueva para esta ficha debe estar activa y tener únicamente el rol Cliente.
                    await AccesoCuentaRepositorio.BloquearCuentaAsync(db, usuarioId, ct);
                    var roles = await RolesActivosAsync(usuarioId, ct);
                    if (roles.Length != 1 || roles[0] != "Cliente")
                        throw new ErrorClientes(
                            MotivoErrorClientes.DatosInvalidos,
                            "Selecciona una cuenta existente, activa y con el rol Cliente.");

                    if (await db.Clientes.AnyAsync(x => x.Id != id && x.UsuarioId == usuarioId, ct))
                        throw CuentaVinculada();
                }

                // Compara todos los campos editables para registrar solo cambios efectivos.
                bool cambiado = (c.Identificacion, c.Nombre, c.Telefono, c.Correo, c.Direccion, c.UsuarioId)
                    != (s.Identificacion, s.Nombre, s.Telefono, s.Correo, s.Direccion, s.UsuarioId);

                if (cambiado)
                {
                    c.Identificacion = s.Identificacion;
                    c.Nombre = s.Nombre;
                    c.Telefono = s.Telefono;
                    c.Correo = s.Correo;
                    c.Direccion = s.Direccion;
                    c.UsuarioId = s.UsuarioId;
                    Registrar(autorId, id, "Editar cliente", "Ficha de cliente actualizada.");
                }

                return new ClienteConsulta
                {
                    Id = c.Id,
                    Identificacion = c.Identificacion,
                    Nombre = c.Nombre,
                    Telefono = c.Telefono,
                    Correo = c.Correo,
                    Direccion = c.Direccion,
                    UsuarioId = c.UsuarioId,
                    Activo = c.Activo
                };
            }, ct);
        }
        catch (DbUpdateException error) when (EscrituraAdministrativa.EsDuplicado(error))
        {
            db.ChangeTracker.Clear();

            // Determina si el duplicado corresponde a la identificación o a la cuenta vinculada.
            if (await db.Clientes.AnyAsync(x => x.Id != id && x.Identificacion == s.Identificacion, ct))
                throw IdentificacionDuplicada();

            if (s.UsuarioId is int usuarioId
                && await db.Clientes.AnyAsync(x => x.Id != id && x.UsuarioId == usuarioId, ct))
                throw CuentaVinculada();

            throw;
        }
    }

    public async Task InactivarAsync(int id, int autorId, CancellationToken ct = default)
    {
        await EscribirAsync(autorId, async () =>
        {
            var c = await CargarAsync(id, ct);

            // Registra la inactivación únicamente cuando la ficha estaba activa.
            if (c.Activo)
            {
                c.Activo = false;
                Registrar(autorId, id, "Inactivar cliente", "Cliente inactivado.");
            }

            return c.Id;
        }, ct);
    }

    // Comparte la validación del autor y la transacción entre la edición y la inactivación.
    private async Task<T> EscribirAsync<T>(int autorId, Func<Task<T>> cambiar, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // Coordina las escrituras de clientes y comprueba el rol vigente del autor bajo bloqueo.
            await EscrituraAdministrativa.BloquearAsync(db, "PitStop.M2.Clientes", ct);
            await AccesoCuentaRepositorio.BloquearCuentaAsync(db, autorId, ct);
            var roles = await RolesActivosAsync(autorId, ct);

            if (autorId <= 0 || roles.Length != 1 || roles[0] is not ("Administrador" or "Recepcionista"))
                throw new ErrorClientes(
                    MotivoErrorClientes.SinPermiso,
                    "Se requiere un administrador o recepcionista activo.");

            // Confirma el cambio y su entrada en la bitácora en la misma transacción.
            var resultado = await cambiar();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            db.ChangeTracker.Clear();

            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorClientes(
                    MotivoErrorClientes.Conflicto,
                    "Otra operación está en curso. Vuelve a consultar antes de reintentar.");

            throw;
        }
    }

    private async Task<Cliente> CargarAsync(int id, CancellationToken ct)
    {
        var c = await db.Clientes.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ErrorClientes(MotivoErrorClientes.NoEncontrado, "No se encontró el cliente.");

        // Recarga la ficha desde la base antes de comparar o modificar sus datos.
        await db.Entry(c).ReloadAsync(ct);
        return c;
    }

    private Task<string?[]> RolesActivosAsync(int id, CancellationToken ct) =>
        (from u in db.Users
         join ur in db.UserRoles on u.Id equals ur.UserId
         join rol in db.Roles on ur.RoleId equals rol.Id
         where u.Id == id && u.Activo
         select rol.Name).ToArrayAsync(ct);

    private void Registrar(int autorId, int clienteId, string accion, string detalle) =>
        db.Bitacoras.Add(new Bitacora
        {
            UsuarioId = autorId,
            Entidad = "Cliente",
            EntidadId = clienteId,
            Accion = accion,
            Detalle = detalle,
            Fecha = reloj.GetUtcNow().UtcDateTime
        });

    private static ErrorClientes IdentificacionDuplicada() =>
        new(MotivoErrorClientes.Conflicto, "La identificación ya está registrada.");

    private static ErrorClientes CuentaVinculada() =>
        new(MotivoErrorClientes.Conflicto, "La cuenta ya está vinculada a un cliente.");
}