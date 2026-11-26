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

// Prepara el correo con la factura en PDF y lo envía mediante SMTP.
namespace PitStop.API.Facturacion;

public sealed class CorreoFacturas(IConfiguracionTallerRepositorio taller, IConfiguration config, IHostEnvironment entorno)
{
    public async Task EnviarAsync(int envioId, string numero, string destino, byte[] pdf, CancellationToken ct)
    {
        // Obtiene la configuración SMTP del taller. Sin ella, el envío se detiene.
        var smtp = (await taller.ConsultarAsync(ct)).Smtp
            ?? throw new InvalidOperationException("Configura SMTP en M1.");

        // Permite una conexión sin cifrado únicamente para un servidor local en desarrollo.
        bool local = entorno.IsDevelopment()
            && (smtp.Host == "localhost" || smtp.Host == "127.0.0.1" || smtp.Host == "::1");

        // Usa TLS desde la conexión en el puerto 465 y STARTTLS en los demás puertos remotos.
        var seguridad = local
            ? SecureSocketOptions.None
            : smtp.Puerto == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

        using var mensaje = new MimeMessage();
        mensaje.From.Add(MailboxAddress.Parse(smtp.Remitente));
        mensaje.To.Add(MailboxAddress.Parse(destino));
        mensaje.Subject = "Factura " + numero;
        // Vincula el identificador del mensaje con el registro del envío.
        mensaje.MessageId = $"pitstop-{envioId}@pitstop.invalid";

        var cuerpo = new BodyBuilder { TextBody = $"Se adjunta la factura completa {numero} de su servicio." };
        // Conserva solo letras y números de la factura al construir el nombre del adjunto.
        cuerpo.Attachments.Add(
            "Factura-" + string.Concat(numero.Where(char.IsLetterOrDigit)) + ".pdf",
            pdf,
            new ContentType("application", "pdf"));
        mensaje.Body = cuerpo.ToMessageBody();

        using var cliente = new MailKit.Net.Smtp.SmtpClient();
        // La conexión, la autenticación y el envío comparten un plazo de 20 segundos y la cancelación externa.
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        plazo.CancelAfter(TimeSpan.FromSeconds(20));

        await cliente.ConnectAsync(smtp.Host, smtp.Puerto, seguridad, plazo.Token);
        // Autentica solo si hay un usuario SMTP configurado y la conexión no es local de desarrollo.
        if (!local && config["Smtp:Usuario"] is { Length: > 0 } usuarioSmtp)
        {
            var contrasenaSmtp = config["Smtp:Contrasena"]
                ?? throw new InvalidOperationException("Falta configurar Smtp:Contrasena.");

            await cliente.AuthenticateAsync(usuarioSmtp, contrasenaSmtp, plazo.Token);
            // Elimina la contraseña de la memoria después de usarla.
        }
        // Desconecta y cierra la conexión al final del envío, incluso si hay un error.
        await cliente.SendAsync(mensaje, plazo.Token);
    }
}

// Procesa en segundo plano la cola de correos de facturas.
public sealed class ProcesadorCorreoFacturas(IServiceScopeFactory scopes, TimeProvider reloj, IConfiguration configuracion,
    ILogger<ProcesadorCorreoFacturas> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // El procesamiento está habilitado por defecto y se puede desactivar en la configuración.
        if (!configuracion.GetValue("Facturacion:ProcesarCorreos", true))
            return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Consulta qué envíos están listos para procesarse a la hora UTC actual.
                using var lectura = scopes.CreateScope();
                var ids = await lectura.ServiceProvider.GetRequiredService<FacturasRepositorio>()
                    .EnviosListosAsync(reloj.GetUtcNow().UtcDateTime, ct);

                // Procesa hasta cuatro envíos en paralelo, con un ámbito de dependencias propio para cada envío.
                await Parallel.ForEachAsync(
                    ids,
                    new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                    async (id, token) =>
                    {
                        using var scope = scopes.CreateScope();
                        var repo = scope.ServiceProvider.GetRequiredService<FacturasRepositorio>();
                        var correo = scope.ServiceProvider.GetRequiredService<CorreoFacturas>();
                        // El repositorio recibe las funciones que generan el PDF y envían el correo.
                        await repo.ProcesarEnvioAsync(id, reloj, DocumentoFactura.Generar, correo.EnviarAsync, token);
                    });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Finaliza el procesamiento cuando se cancela el servicio.
                return;
            }
            catch (Exception error)
            {
                log.LogError(error, "Error al procesar la cola de facturas.");
            }

            // Espera dos segundos antes de volver a consultar la cola.
            await Task.Delay(TimeSpan.FromSeconds(2), reloj, ct);
        }
    }
}