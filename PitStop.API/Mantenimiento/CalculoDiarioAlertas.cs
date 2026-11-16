using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PitStop.LogicaNegocio.Mantenimiento;

namespace PitStop.API.Mantenimiento;

public sealed class CalculoDiarioAlertas(IServiceScopeFactory fabrica, TimeProvider reloj,
    ILogger<CalculoDiarioAlertas> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TimeSpan espera;
            try
            {
                await using var scope = fabrica.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ServicioAlertas>().CalcularDiarioAsync(ct);
                var ahora = reloj.GetUtcNow().UtcDateTime;
                espera = ahora.Date.AddDays(1) - ahora;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogError(error, "Falló el cálculo de alertas. Se reintentará en cinco minutos.");
                espera = TimeSpan.FromMinutes(5);
            }
            await Task.Delay(espera, reloj, ct);
        }
    }
}
