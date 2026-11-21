using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.Modelos;

// Gestiona la emisión de facturas, el registro de pagos y la preparación del envío por correo.
namespace PitStop.Datos.Repositorios;

public sealed partial class FacturasRepositorio(PitStopDbContext db, IUsuariosConsultaRepositorio usuarios)
{
    public async Task<T> EnTransaccionAsync<T>(
        int autorId,
        Func<string, Task<T>> operacion,
        CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // Adquirir los mismos recursos, en el mismo orden que M3.
            foreach (string recurso in new[]
            {
                "PitStop.M1.Administracion",
                "PitStop.M2.Clientes",
                "PitStop.M2.Vehiculos",
                "PitStop.M3.Ordenes"
            })
                await EscrituraAdministrativa.BloquearAsync(db, recurso, ct);

            // Consulta el estado y el rol del autor después de bloquear su cuenta.
            await AccesoCuentaRepositorio.BloquearCuentaAsync(db, autorId, ct);
            var usuario = await usuarios.ObtenerAsync(autorId, ct);

            if (usuario is null || !usuario.Activo || usuario.Rol is not ("Administrador" or "Recepcionista"))
                throw new ErrorAdministracion(
                    MotivoAdministracion.SinPermiso,
                    "Se requiere una cuenta activa de recepción o administración.");

            // Entrega el rol vigente a la operación y confirma la transacción cuando termina.
            var resultado = await operacion(usuario.Rol);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            db.ChangeTracker.Clear();

            // Convierte los duplicados y los errores de bloqueo contemplados en conflictos de facturación.
            if (error is DbUpdateException escritura && EscrituraAdministrativa.EsDuplicado(escritura))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Ya existe la factura o el número solicitado.");

            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Otra operación está en curso. Vuelve a consultar la orden.");

            throw;
        }
    }

    // Una orden tiene factura vigente si existe una factura en un estado distinto de Anulada.
    public Task<bool> TieneVigenteAsync(int ordenId, CancellationToken ct) =>
        db.Facturas.AnyAsync(f => f.OrdenId == ordenId && f.Estado != "Anulada", ct);

    public async Task<string> SiguienteNumeroAsync(CancellationToken ct)
    {
        // Incluye facturas anuladas. Los números antiguos de otras series no consumen la serie PIT.
        long ultimo = await db.Database.SqlQuery<long>($"""
            SELECT COALESCE(MAX(TRY_CONVERT(bigint,SUBSTRING(Numero,5,16))),CONVERT(bigint,0)) AS [Value]
            FROM dbo.Facturas
            WHERE LEFT(Numero,4)='PIT-' AND LEN(Numero)>4
              AND SUBSTRING(Numero,5,16) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
            """).SingleAsync(ct);

        if (ultimo == 9999999999999999L)
            throw new ErrorAdministracion(MotivoAdministracion.Conflicto, "Se agotó la numeración de facturas.");

        // Completa con ceros a la izquierda hasta un mínimo de seis dígitos.
        return "PIT-" + (ultimo + 1).ToString("D6", CultureInfo.InvariantCulture);
    }

    public async Task GuardarEmisionAsync(
        Factura factura,
        CabeceraEmision? cabecera,
        IReadOnlyList<LineaFacturaEmitida> lineas,
        CancellationToken ct)
    {
        // Conserva en JSON los datos de cabecera disponibles al emitir la factura.
        factura.DatosEmisionJson = cabecera is null ? null : JsonSerializer.Serialize(cabecera);

        // El primer guardado obtiene la PK. El commit cubre ambos guardados.
        db.Facturas.Add(factura);
        await db.SaveChangesAsync(ct);

        foreach (var linea in lineas)
        {
            db.FacturasDetalle.Add(new FacturaDetalle
            {
                FacturaId = factura.Id,
                Descripcion = linea.Descripcion,
                Cantidad = linea.Cantidad,
                PrecioUnitario = linea.PrecioUnitario,
                TotalLinea = linea.TotalLinea
            });
        }

        db.Bitacoras.Add(new Bitacora
        {
            Entidad = "Factura",
            EntidadId = factura.Id,
            UsuarioId = factura.EmitidaPorId,
            Fecha = factura.FechaEmision,
            Accion = "Emitir factura",
            Detalle = $"Factura {factura.Numero} emitida para la orden {factura.OrdenId}."
        });

        await db.SaveChangesAsync(ct);
    }

    public async Task<Factura?> CargarParaPagoAsync(int id, CancellationToken ct)
    {
        var factura = await db.Facturas.SingleOrDefaultAsync(f => f.Id == id, ct);

        // Recarga la factura desde la base para obtener su estado actual antes de procesar el pago.
        if (factura is not null)
            await db.Entry(factura).ReloadAsync(ct);

        return factura;
    }

    public Task<Pago?> ObtenerPagoAsync(int facturaId, CancellationToken ct) =>
        db.Pagos.AsNoTracking().SingleOrDefaultAsync(p => p.FacturaId == facturaId, ct);

    // Impide cobrar otra vez una orden cuyo pago anterior se conserva.
    public Task<bool> TienePagoAnteriorAsync(int ordenId, int facturaId, CancellationToken ct) =>
        db.Pagos.AnyAsync(p => db.Facturas.Any(f =>
            f.Id == p.FacturaId
            && f.OrdenId == ordenId
            && f.Id != facturaId), ct);

    public async Task GuardarPagoAsync(
        Factura factura,
        RegistrarPagoSolicitud solicitud,
        int autorId,
        DateTime fecha,
        string destino,
        CancellationToken ct)
    {
        db.Pagos.Add(new Pago
        {
            FacturaId = factura.Id,
            Metodo = solicitud.Metodo,
            Monto = solicitud.Monto!.Value,
            Referencia = solicitud.Referencia,
            FechaPago = fecha,
            RegistradoPorId = autorId
        });

        // Guarda el pago, el estado de la factura, el envío pendiente y la bitácora en la misma operación.
        factura.Estado = "Pagada";
        AgregarEnvio(factura.Id, destino, fecha);

        db.Bitacoras.Add(new Bitacora
        {
            UsuarioId = autorId,
            Entidad = "Factura",
            EntidadId = factura.Id,
            Accion = "Registrar pago",
            Detalle = $"Pago total de la factura {factura.Numero}. Método: {solicitud.Metodo}.",
            Fecha = fecha
        });

        await db.SaveChangesAsync(ct);
    }

    // Agrega el correo a la cola para que el servicio en segundo plano procese el envío.
    private EnvioCorreo AgregarEnvio(int facturaId, string destino, DateTime fecha)
    {
        var envio = new EnvioCorreo
        {
            FacturaId = facturaId,
            Destino = destino,
            Estado = "Pendiente",
            CreadoEn = fecha
        };

        db.EnviosCorreo.Add(envio);
        return envio;
    }

    public async Task<PagoRegistrado> ConsultarPagoAsync(Factura factura, CancellationToken ct)
    {
        var pago = await ObtenerPagoAsync(factura.Id, ct)
            ?? throw new InvalidOperationException("La factura pagada requiere su pago registrado.");

        // El primer registro es el envío inicial. Los futuros reenvíos conservarán sus propios registros.
        var envio = await db.EnviosCorreo
            .AsNoTracking()
            .Where(e => e.FacturaId == factura.Id)
            .OrderBy(e => e.Id)
            .Select(e => new { e.Id, e.Estado })
            .FirstOrDefaultAsync(ct);

        return new PagoRegistrado(
            pago.Id,
            factura.Id,
            factura.Numero,
            factura.Estado,
            pago.Metodo,
            pago.Monto,
            pago.Referencia,
            DateTime.SpecifyKind(pago.FechaPago, DateTimeKind.Utc),
            pago.RegistradoPorId,
            envio?.Id,
            envio?.Estado);
    }
}