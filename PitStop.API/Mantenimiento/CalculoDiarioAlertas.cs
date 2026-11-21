using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PitStop.LogicaNegocio.Mantenimiento;

// Ejecuta en segundo plano el cálculo diario de alertas de mantenimiento.
namespace PitStop.API.Mantenimiento;

public sealed class CalculoDiarioAlertas(
    IServiceScopeFactory fabrica,
    TimeProvider reloj,
    ILogger<CalculoDiarioAlertas> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // El primer cálculo se ejecuta al iniciar el servicio.
        while (!ct.IsCancellationRequested)
        {
            TimeSpan espera;
            try
            {
                // Crea un ámbito por ejecución y libera sus dependencias al salir del bloque.
                await using var scope = fabrica.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ServicioAlertas>().CalcularDiarioAsync(ct);

                // Tras un cálculo exitoso, espera hasta la próxima medianoche UTC.
                var ahora = reloj.GetUtcNow().UtcDateTime;
                espera = ahora.Date.AddDays(1) - ahora;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Termina el ciclo si se cancela el servicio durante el cálculo.
                return;
            }
            catch (Exception error)
            {
                // Registra el fallo y programa un reintento en cinco minutos.
                logger.LogError(error, "Falló el cálculo de alertas. Se reintentará en cinco minutos.");
                espera = TimeSpan.FromMinutes(5);
            }

            // Usa el reloj del servicio y permite interrumpir la espera al cancelar.
            await Task.Delay(espera, reloj, ct);
        }
    }
}