using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;

// Coordina el inicio de sesión dentro de una transacción con un bloqueo por cuenta.
namespace PitStop.Datos.Repositorios;

public sealed class AccesoCuentaRepositorio(PitStopDbContext db, ILookupNormalizer normalizador)
{
    // El contador de Identity y la emisión de la sesión corresponden al mismo estado de la cuenta.
    public async Task<T?> DuranteLoginAsync<T>(
        string correo,
        Func<Task<T?>> autenticar,
        CancellationToken ct)
        where T : class
    {
        // Usa el mismo criterio de normalización que Identity para buscar la cuenta por correo.
        string? normalizado = normalizador.NormalizeEmail(correo);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        int? id = await db.Users
            .Where(u => u.NormalizedEmail == normalizado)
            .Select(u => (int?)u.Id)
            .SingleOrDefaultAsync(ct);

        if (id is null)
            return null;

        // Tras obtener el bloqueo, vuelve a comprobar que el correo corresponda a esa cuenta y que siga activa.
        await BloquearCuentaAsync(db, id.Value, ct);
        if (!await db.Users.AnyAsync(
                u => u.Id == id && u.NormalizedEmail == normalizado && u.Activo,
                ct))
            return null;

        // También se admite login si el cliente envió un bearer en esta petición pública.
        // En ese caso JwtBearer pudo cargar la cuenta antes de que obtuviéramos el bloqueo.
        var yaCargado = db.Users.Local.FirstOrDefault(u => u.Id == id);
        if (yaCargado is not null)
            await db.Entry(yaCargado).ReloadAsync(ct);

        // Ejecuta la autenticación con el bloqueo de la cuenta todavía vigente.
        var resultado = await autenticar();

        // Un rechazo también puede haber actualizado intentos y bloqueo.
        await tx.CommitAsync(ct);
        return resultado;
    }

    // Usa el ID en la clave del bloqueo para coordinar el acceso a cada cuenta por separado.
    internal static Task BloquearCuentaAsync(PitStopDbContext db, int id, CancellationToken ct) =>
        EscrituraAdministrativa.BloquearAsync(
            db,
            "PitStop.M1.Cuenta." + id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ct);
}