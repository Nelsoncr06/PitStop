using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using MailKit.Security;
using MimeKit;
using PitStop.Datos.Repositorios;
using PitStop.LogicaNegocio.Facturacion;

namespace PitStop.API.Facturacion;

public sealed class CorreoFacturas(IConfiguracionTallerRepositorio taller, IConfiguration config, IHostEnvironment entorno)
{
    public async Task EnviarAsync(int envioId, string numero, string destino, byte[] pdf, CancellationToken ct)
    {
        var smtp = (await taller.ConsultarAsync(ct)).Smtp ?? throw new InvalidOperationException("Configura SMTP en M1.");
        bool local = entorno.IsDevelopment() && (smtp.Host == "localhost" || smtp.Host == "127.0.0.1" || smtp.Host == "::1");
        var seguridad = local ? SecureSocketOptions.None : smtp.Puerto == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        using var mensaje = new MimeMessage();
        mensaje.From.Add(MailboxAddress.Parse(smtp.Remitente));
        mensaje.To.Add(MailboxAddress.Parse(destino));
        mensaje.Subject = "Factura " + numero;
        mensaje.MessageId = $"pitstop-{envioId}@pitstop.invalid";
        var cuerpo = new BodyBuilder { TextBody = $"Se adjunta la factura completa {numero} de su servicio." };
        cuerpo.Attachments.Add("Factura-" + string.Concat(numero.Where(char.IsLetterOrDigit)) + ".pdf", pdf, new ContentType("application","pdf"));
        mensaje.Body = cuerpo.ToMessageBody();
        using var cliente = new MailKit.Net.Smtp.SmtpClient();
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        plazo.CancelAfter(TimeSpan.FromSeconds(20));
        await cliente.ConnectAsync(smtp.Host,smtp.Puerto,seguridad,plazo.Token);
        if (!local && !string.IsNullOrEmpty(config["Smtp:Usuario"]))
            await cliente.AuthenticateAsync(config["Smtp:Usuario"],config["Smtp:Contrasena"],plazo.Token);
        await cliente.SendAsync(mensaje,plazo.Token);
        // La aceptación SMTP ya constituye éxito aunque falle el cierre de la conexión.
    }
}

public sealed class ProcesadorCorreoFacturas(IServiceScopeFactory scopes, TimeProvider reloj, IConfiguration configuracion,
    ILogger<ProcesadorCorreoFacturas> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!configuracion.GetValue("Facturacion:ProcesarCorreos", true)) return;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var lectura = scopes.CreateScope();
                var ids = await lectura.ServiceProvider.GetRequiredService<FacturasRepositorio>()
                    .EnviosListosAsync(reloj.GetUtcNow().UtcDateTime,ct);
                await Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                    async (id, token) =>
                {
                    using var scope = scopes.CreateScope();
                    var repo = scope.ServiceProvider.GetRequiredService<FacturasRepositorio>();
                    var correo = scope.ServiceProvider.GetRequiredService<CorreoFacturas>();
                    await repo.ProcesarEnvioAsync(id,reloj,DocumentoFactura.Generar,correo.EnviarAsync,token);
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception error) { log.LogError(error,"Error al procesar la cola de facturas."); }
            await Task.Delay(TimeSpan.FromSeconds(2),reloj,ct);
        }
    }
}
