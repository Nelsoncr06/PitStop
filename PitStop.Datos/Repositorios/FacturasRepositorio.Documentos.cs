using System;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Facturacion;
using PitStop.Entidades.Modelos;

// Consulta facturas, archiva el PDF original y registra anulaciones y solicitudes de reenvío.
namespace PitStop.Datos.Repositorios;

public sealed partial class FacturasRepositorio
{
    // Proyecta los campos que necesita el listado de facturas.
    private static readonly Expression<Func<Factura, FilaFactura>> Fila = f => new FilaFactura(
        f.Id,
        f.Numero,
        f.OrdenId,
        f.ClienteId,
        DateTime.SpecifyKind(f.FechaEmision, DateTimeKind.Utc),
        f.Estado,
        f.Total);

    // El personal autorizado puede consultar todas las facturas. El cliente accede a las de su ficha activa.
    private IQueryable<Factura> Visibles(int usuario, string rol) => rol switch
    {
        "Administrador" or "Recepcionista" => db.Facturas.AsNoTracking(),
        "Cliente" => db.Facturas.AsNoTracking().Where(f => db.Clientes.Any(c =>
            c.Id == f.ClienteId && c.Activo && c.UsuarioId == usuario)),
        _ => throw new ErrorAdministracion(MotivoAdministracion.SinPermiso, "Sin acceso a facturas.")
    };

    public async Task<PaginaFacturas> BuscarAsync(
        FiltroFacturas filtro,
        int usuario,
        string rol,
        CancellationToken ct)
    {
        var q = Visibles(usuario, rol);

        if (!string.IsNullOrWhiteSpace(filtro.Numero))
            q = q.Where(f => f.Numero.Contains(filtro.Numero.Trim()));

        if (filtro.ClienteId.HasValue)
            q = q.Where(f => f.ClienteId == filtro.ClienteId);

        if (filtro.Estado != null)
            q = q.Where(f => f.Estado == filtro.Estado);

        // Incluye los días completos indicados en ambos extremos del filtro.
        if (filtro.FechaDesde is DateOnly d)
        {
            var inicio = d.ToDateTime(TimeOnly.MinValue);
            q = q.Where(f => f.FechaEmision >= inicio);
        }

        if (filtro.FechaHasta is DateOnly h)
        {
            var fin = h.ToDateTime(TimeOnly.MaxValue);
            q = q.Where(f => f.FechaEmision <= fin);
        }

        int total = await q.CountAsync(ct);
        long salto = ((long)filtro.Pagina - 1) * filtro.TamanoPagina;

        // Muestra primero las facturas más recientes y usa el ID para desempatar.
        FilaFactura[] filas = salto >= total
            ? []
            : await q
                .OrderByDescending(f => f.FechaEmision)
                .ThenByDescending(f => f.Id)
                .Skip((int)salto)
                .Take(filtro.TamanoPagina)
                .Select(Fila)
                .ToArrayAsync(ct);

        return new(filtro.Pagina, filtro.TamanoPagina, total, filas);
    }

    public async Task<DetalleFactura> DetalleAsync(int id, int usuario, string rol, CancellationToken ct) =>
        await LeerDetalleAsync(Visibles(usuario, rol).Where(f => f.Id == id), ct);

    private async Task<DetalleFactura> LeerDetalleAsync(IQueryable<Factura> q, CancellationToken ct)
    {
        // Recupera los datos de la factura y el estado de su envío más reciente.
        var f = await q.Select(x => new
        {
            x.Id,
            x.Numero,
            x.FechaEmision,
            x.OrdenId,
            x.ClienteId,
            x.Estado,
            x.FacturaSustituidaId,
            x.PagoReconocidoId,
            x.Total,
            x.DatosEmisionJson,
            x.Subtotal,
            x.PorcentajeIva,
            x.MontoIva,
            x.MotivoAnulacion,
            Ultimo = db.EnviosCorreo
                    .Where(e => e.FacturaId == x.Id)
                    .OrderByDescending(e => e.Id)
                    .Select(e => e.Estado)
                    .FirstOrDefault()
        })
            .SingleOrDefaultAsync(ct)
            ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "Factura no disponible.");

        var lineas = await db.FacturasDetalle
            .Where(l => l.FacturaId == f.Id)
            .OrderBy(l => l.Id)
            .Select(l => new LineaFacturaEmitida(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.TotalLinea))
            .ToArrayAsync(ct);

        var fila = new FilaFactura(
            f.Id,
            f.Numero,
            f.OrdenId,
            f.ClienteId,
            DateTime.SpecifyKind(f.FechaEmision, DateTimeKind.Utc),
            f.Estado,
            f.Total);

        // Usa la cabecera guardada al emitir la factura, si está disponible.
        return new(
            fila,
            f.DatosEmisionJson == null ? null : JsonSerializer.Deserialize<CabeceraEmision>(f.DatosEmisionJson),
            f.Subtotal,
            f.PorcentajeIva,
            f.MontoIva,
            lineas,
            f.MotivoAnulacion,
            f.Ultimo,
            f.FacturaSustituidaId,
            f.PagoReconocidoId);
    }

    // Coordina las operaciones que afectan a una misma factura.
    private Task BloquearFacturaAsync(int id, CancellationToken ct) =>
        EscrituraAdministrativa.BloquearAsync(db, "PitStop.M9.Factura." + id, ct);

    public Task<byte[]> DocumentoAsync(
        int id,
        int usuario,
        string rol,
        Func<DetalleFactura, byte[]> generar,
        CancellationToken ct) =>
        ArchivarAsync(id, Visibles(usuario, rol).Where(f => f.Id == id), generar, ct);

    private async Task<byte[]> ArchivarAsync(
        int id,
        IQueryable<Factura> visible,
        Func<DetalleFactura, byte[]> generar,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await BloquearFacturaAsync(id, ct);

        var original = await visible
            .Select(f => new { f.PdfOriginal })
            .SingleOrDefaultAsync(ct)
            ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "Factura no disponible.");

        // Reutiliza el PDF archivado. Si falta, comprueba si ya hubo un envío exitoso.
        var pdf = original.PdfOriginal;
        if (pdf == null)
        {
            if (await db.EnviosCorreo.AnyAsync(e => e.FacturaId == id && e.Estado == "Enviado", ct))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "El PDF original del envío histórico requiere recuperación.");

            pdf = generar(await LeerDetalleAsync(visible, ct));
            await db.Facturas
                .Where(f => f.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(f => f.PdfOriginal, pdf), ct);
        }

        await tx.CommitAsync(ct);
        return pdf;
    }

    public Task<int> AnularAsync(int id, int autor, string motivo, DateTime ahora, CancellationToken ct) =>
        EnTransaccionAsync(autor, async rol =>
        {
            if (rol != "Administrador")
                throw new ErrorAdministracion(MotivoAdministracion.SinPermiso, "Se requiere administrador.");

            motivo = motivo.Trim();
            if (motivo.Length < 10)
                throw new ErrorAdministracion(
                    MotivoAdministracion.DatosInvalidos,
                    "Escribe al menos diez caracteres de motivo.");

            await BloquearFacturaAsync(id, ct);

            var f = await CargarParaPagoAsync(id, ct)
                ?? throw new ErrorAdministracion(MotivoAdministracion.NoEncontrado, "Factura inexistente.");

            // Repetir la anulación con el mismo motivo devuelve el ID sin duplicar la entrada en bitácora.
            if (f.Estado == "Anulada" && f.MotivoAnulacion == motivo)
                return id;

            if (f.Estado != "Pendiente"
                || await db.OrdenesTrabajo.AnyAsync(o => o.Id == f.OrdenId && o.Estado == "Entregada", ct))
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "Solo se anula una factura pendiente antes de entregar la orden.");

            f.Estado = "Anulada";
            f.MotivoAnulacion = motivo;

            db.Bitacoras.Add(new Bitacora
            {
                Entidad = "Factura",
                EntidadId = id,
                UsuarioId = autor,
                Fecha = ahora,
                Accion = "Anular factura",
                Detalle = motivo
            });

            await db.SaveChangesAsync(ct);
            return id;
        }, ct);

    // Prioriza el correo de la cabecera de emisión, luego el del primer envío y por último el correo actual del cliente.
    private async Task<string> DestinoOriginalAsync(DetalleFactura f, CancellationToken ct) =>
        f.Cabecera?.Correo
        ?? await db.EnviosCorreo
            .Where(e => e.FacturaId == f.Factura.Id)
            .OrderBy(e => e.Id)
            .Select(e => e.Destino)
            .FirstOrDefaultAsync(ct)
        ?? await db.Clientes
            .Where(c => c.Id == f.Factura.ClienteId)
            .Select(c => c.Correo)
            .SingleAsync(ct);

    public Task<int> ReenviarAsync(
        int id,
        int autor,
        string? destino,
        DateTime ahora,
        CancellationToken ct) =>
        EnTransaccionAsync(autor, async rol =>
        {
            await BloquearFacturaAsync(id, ct);
            var f = await DetalleAsync(id, autor, rol, ct);

            if (f.Factura.Estado != "Pagada")
                throw new ErrorAdministracion(
                    MotivoAdministracion.Conflicto,
                    "El reenvío requiere una factura pagada.");

            destino ??= await DestinoOriginalAsync(f, ct);

            // Exige una sola dirección de correo y rechaza los saltos de línea.
            if (!System.Net.Mail.MailAddress.TryCreate(destino, out var correo)
                || correo.Address != destino
                || destino.IndexOfAny(['\r', '\n']) >= 0)
                throw new ErrorAdministracion(
                    MotivoAdministracion.DatosInvalidos,
                    "Indica un solo correo válido.");

            // Agrega un envío pendiente a la cola y deja constancia de la solicitud manual.
            var envio = AgregarEnvio(id, destino, ahora);
            db.Bitacoras.Add(new Bitacora
            {
                UsuarioId = autor,
                Entidad = "Factura",
                EntidadId = id,
                Fecha = ahora,
                Accion = "Reenviar factura",
                Detalle = "Solicitud de reenvío manual."
            });

            await db.SaveChangesAsync(ct);
            return envio.Id;
        }, ct);
}