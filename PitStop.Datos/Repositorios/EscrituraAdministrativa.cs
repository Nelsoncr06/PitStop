using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Administracion;

namespace PitStop.Datos.Repositorios;

internal static class EscrituraAdministrativa
{
    // Serializa las pocas escrituras administrativas y vuelve a leer el permiso dentro
    // de la transacción. Un segundo cambio evalúa el resultado ya confirmado del primero.
    internal static async Task<T> EjecutarAsync<T>(PitStopDbContext db, int autorId, Func<Task<T>> cambiar,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await BloquearAsync(db, "PitStop.M1.Administracion", ct);

            var roles = await (from u in db.Users
                               join ur in db.UserRoles on u.Id equals ur.UserId
                               join r in db.Roles on ur.RoleId equals r.Id
                               where u.Id == autorId && u.Activo
                               select r.Name).ToListAsync(ct);
            if (roles.Count != 1 || roles[0] != "Administrador")
                throw new ErrorAdministracion(MotivoAdministracion.SinPermiso, "Se requiere un administrador activo.");

            var resultado = await cambiar();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            // Dispose de la transacción sin commit revierte también los guardados intermedios de Identity.
            db.ChangeTracker.Clear();
            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorAdministracion(MotivoAdministracion.Conflicto,
                    "Otro cambio está en curso. Vuelve a consultar antes de reintentar.");
            throw;
        }
    }

    internal static Task BloquearAsync(PitStopDbContext db, string recurso, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @resultado int;
            EXEC @resultado = sys.sp_getapplock @Resource = {recurso},
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            IF @resultado < 0
            BEGIN
                ;THROW 51021, N'Operación de seguridad ocupada.', 1;
            END;
            """, ct);

    internal static bool EsDuplicado(DbUpdateException error) =>
        error.GetBaseException() is SqlException sql && sql.Errors.Cast<SqlError>().Any(e => e.Number is 2601 or 2627);
}
