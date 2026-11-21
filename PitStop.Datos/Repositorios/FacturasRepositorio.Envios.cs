using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.Modelos;

// Selecciona los correos de facturas listos para procesar y registra el resultado de cada intento.
namespace PitStop.Datos.Repositorios;

public sealed partial class FacturasRepositorio
{
    private IQueryable<EnvioCorreo> Vencidos(DateTime ahora)
    {
        // Procesa solo facturas pagadas con menos de cuatro intentos.
        // Un envío fallido puede reintentarse tras cinco minutos o si carece de fecha de último intento.
        var limite = ahora.AddMinutes(-5);

        return db.EnviosCorreo.Where(e =>
            db.Facturas.Any(f => f.Id == e.FacturaId && f.Estado == "Pagada")
            && e.Intentos < 4
            && (e.Estado == "Pendiente"
                || (e.Estado == "Fallido"
                    && (e.FechaUltimoIntento == null || e.FechaUltimoIntento <= limite))));
    }

    // Toma hasta 25 envíos por lote, empezando por los más antiguos.
    public Task<int[]> EnviosListosAsync(DateTime ahora, CancellationToken ct) =>
        Vencidos(ahora)
            .OrderBy(e => e.CreadoEn)
            .ThenBy(e => e.Id)
            .Select(e => e.Id)
            .Take(25)
            .ToArrayAsync(ct);

    public async Task ProcesarEnvioAsync(
        int envioId,
        TimeProvider reloj,
        Func<DetalleFactura, byte[]> generar,
        Func<int, string, string, byte[], CancellationToken, Task> enviar,
        CancellationToken ct)
    {
        var tarea = await Vencidos(reloj.GetUtcNow().UtcDateTime)
            .Where(e => e.Id == envioId)
            .Select(e => new
            {
                e.FacturaId,
                Numero = db.Facturas
                    .Where(f => f.Id == e.FacturaId)
                    .Select(f => f.Numero)
                    .Single()
            })
            .SingleOrDefaultAsync(ct);

        if (tarea == null)
            return;

        byte[]? pdf = null;
        string? error = null;

        try
        {
            // Confirmar el original ANTES de entregarlo al servidor SMTP.
            pdf = await ArchivarAsync(
                tarea.FacturaId,
                db.Facturas.AsNoTracking().Where(f => f.Id == tarea.FacturaId),
                generar,
                ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            error = "Preparación del PDF: " + ex.GetType().Name;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await BloquearFacturaAsync(tarea.FacturaId, ct);

        // Otra instancia pudo enviar o anular mientras se preparaba el archivo.
        var envio = await Vencidos(reloj.GetUtcNow().UtcDateTime)
            .SingleOrDefaultAsync(e => e.Id == envioId, ct);

        if (envio == null)
            return;

        // Solo llama al servicio SMTP cuando dispone del PDF archivado.
        if (pdf != null)
        {
            try
            {
                await enviar(envio.Id, tarea.Numero, envio.Destino, pdf, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                error = "Envío SMTP: " + ex.GetType().Name;
            }
        }

        // Actualiza la cola y guarda el historial del intento en la misma transacción.
        var fecha = reloj.GetUtcNow().UtcDateTime;
        envio.Intentos++;
        envio.FechaUltimoIntento = fecha;
        envio.Estado = error == null ? "Enviado" : "Fallido";
        envio.DetalleError = error;

        db.IntentosEnvioCorreo.Add(new IntentoEnvioCorreo
        {
            EnvioCorreoId = envio.Id,
            Destino = envio.Destino,
            FechaIntento = fecha,
            Exitoso = error == null,
            DetalleError = error
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}