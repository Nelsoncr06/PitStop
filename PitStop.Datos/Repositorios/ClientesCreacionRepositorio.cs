using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.Modelos;

namespace PitStop.Datos.Repositorios;

// clase de repositorio para la creación de clientes, implementa IClientesCreacionRepositorio
//realiza operaciones de creación de clientes en la base de datos utilizando Entity Framework Core

public sealed class ClientesCreacionRepositorio(PitStopDbContext contexto, TimeProvider reloj)
    : IClientesCreacionRepositorio
{
    public async Task<ClienteConsulta> CrearAsync(CrearClienteSolicitud solicitud, int autorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (autorId <= 0) throw SinPermiso();

        try
        {
            await using var transaccion = await contexto.Database.BeginTransactionAsync(cancellationToken);
            await EscrituraAdministrativa.BloquearAsync(contexto, "PitStop.M2.Clientes", cancellationToken);
            // M1 usa el mismo bloqueo por cuenta para coordinar edición de rol e inactivación.
            await AccesoCuentaRepositorio.BloquearCuentaAsync(contexto, autorId, cancellationToken);
            var rolesAutor = await RolesActivosAsync(autorId, cancellationToken);
            if (rolesAutor.Length != 1 || rolesAutor[0] is not ("Administrador" or "Recepcionista"))
                throw SinPermiso();

            if (await contexto.Clientes.AnyAsync(c => c.Identificacion == solicitud.Identificacion, cancellationToken))
                throw IdentificacionDuplicada();

            if (solicitud.UsuarioId is int usuarioId)
            {
                await AccesoCuentaRepositorio.BloquearCuentaAsync(contexto, usuarioId, cancellationToken);
                var rolesUsuario = await RolesActivosAsync(usuarioId, cancellationToken);
                if (rolesUsuario.Length != 1 || rolesUsuario[0] != "Cliente")
                    throw new ErrorClientes(MotivoErrorClientes.DatosInvalidos,
                        "Selecciona una cuenta existente, activa y con el rol Cliente.");
                if (await contexto.Clientes.AnyAsync(c => c.UsuarioId == usuarioId, cancellationToken))
                    throw UsuarioVinculado();
            }

            var cliente = new Cliente
            {
                Identificacion = solicitud.Identificacion, Nombre = solicitud.Nombre,
                Telefono = solicitud.Telefono, Correo = solicitud.Correo, Direccion = solicitud.Direccion,
                UsuarioId = solicitud.UsuarioId, Activo = true
            };
            contexto.Clientes.Add(cliente);
            await contexto.SaveChangesAsync(cancellationToken);

            contexto.Bitacoras.Add(new Bitacora
            {
                UsuarioId = autorId, Accion = "Crear cliente", Entidad = "Cliente", EntidadId = cliente.Id,
                Detalle = "Alta de cliente.", Fecha = reloj.GetUtcNow().UtcDateTime
            });
            await contexto.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);

            return new ClienteConsulta
            {
                Id = cliente.Id, Identificacion = cliente.Identificacion, Nombre = cliente.Nombre,
                Telefono = cliente.Telefono, Correo = cliente.Correo, Direccion = cliente.Direccion,
                Activo = cliente.Activo, UsuarioId = cliente.UsuarioId
            };
        }
        catch (DbUpdateException error) when (EscrituraAdministrativa.EsDuplicado(error))
        {
            contexto.ChangeTracker.Clear();
            // La transacción ya se ha dispuesto y revertido antes de estas consultas.
            if (await contexto.Clientes.AnyAsync(c => c.Identificacion == solicitud.Identificacion, cancellationToken))
                throw IdentificacionDuplicada();
            if (solicitud.UsuarioId is int id && await contexto.Clientes.AnyAsync(c => c.UsuarioId == id, cancellationToken))
                throw UsuarioVinculado();
            throw;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
        {
            contexto.ChangeTracker.Clear();
            throw new ErrorClientes(MotivoErrorClientes.Conflicto,
                "Otra operación está en curso. Vuelve a consultar antes de reintentar.");
        }
        catch
        {
            contexto.ChangeTracker.Clear();
            throw;
        }
    }

    private Task<string?[]> RolesActivosAsync(int id, CancellationToken ct) =>
        (from u in contexto.Users join ur in contexto.UserRoles on u.Id equals ur.UserId
         join rol in contexto.Roles on ur.RoleId equals rol.Id
         where u.Id == id && u.Activo select rol.Name).ToArrayAsync(ct);

    private static ErrorClientes IdentificacionDuplicada() =>
        new(MotivoErrorClientes.Conflicto, "La identificación ya está registrada.");
    private static ErrorClientes UsuarioVinculado() =>
        new(MotivoErrorClientes.Conflicto, "La cuenta ya está vinculada a un cliente.");
    private static ErrorClientes SinPermiso() =>
        new(MotivoErrorClientes.SinPermiso, "Se requiere un administrador o recepcionista activo.");
}
