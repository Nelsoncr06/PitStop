using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.Entidades.DTOs.Ordenes;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.Entidades.Modelos;

// Gestiona las órdenes de trabajo y sus consultas.
namespace PitStop.Datos.Repositorios;

public sealed class OrdenesRepositorio(PitStopDbContext db, IUsuariosConsultaRepositorio usuarios,
    IClientesConsultaRepositorio clientes, IVehiculosRepositorio vehiculos,
    ICatalogosRepositorio catalogos, TimeProvider reloj) : IOrdenesRepositorio
{
    // Proyecta la orden con la placa y los nombres del cliente y del mecánico.
    private Expression<Func<OrdenTrabajo, OrdenConsulta>> Campos => o => new OrdenConsulta
    {
        Id = o.Id,
        Numero = o.Numero,
        VehiculoId = o.VehiculoId,
        ClienteId = o.ClienteId,
        MecanicoId = o.MecanicoId,
        CreadaPorId = o.CreadaPorId,
        Estado = o.Estado,
        KmIngreso = o.KmIngreso,
        Motivo = o.Motivo,
        ObservacionesDiagnostico = o.ObservacionesDiagnostico,
        MotivoCancelacion = o.MotivoCancelacion,
        FechaCreacion = DateTime.SpecifyKind(o.FechaCreacion, DateTimeKind.Utc),
        FechaEntrega = o.FechaEntrega.HasValue ? DateTime.SpecifyKind(o.FechaEntrega.Value, DateTimeKind.Utc) : null,
        Placa = db.Vehiculos.Where(v => v.Id == o.VehiculoId).Select(v => v.Placa).FirstOrDefault() ?? string.Empty,
        ClienteNombre = db.Clientes.Where(c => c.Id == o.ClienteId).Select(c => c.Nombre).FirstOrDefault() ?? string.Empty,
        MecanicoNombre = db.Users.Where(u => u.Id == o.MecanicoId).Select(u => u.Nombre).FirstOrDefault()
    };

    // Valida al cliente, el vehículo y el kilometraje antes de registrar la orden.
    public Task<OrdenConsulta> CrearAsync(CrearOrdenSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, s.MecanicoId, async autor =>
        {
            ExigirRecepcion(autor);
            if (s.MecanicoId is int mecanicoId) await ExigirMecanicoAsync(mecanicoId, ct);
            var cliente = await clientes.ObtenerAsync(s.ClienteId!.Value, autorId, autor.Rol, ct);
            var vehiculo = await vehiculos.ObtenerAsync(s.VehiculoId!.Value, autorId, autor.Rol, ct);
            if (cliente is null || !cliente.Activo || vehiculo is null || !vehiculo.Activo || vehiculo.ClienteId != cliente.Id)
                throw new ErrorOrdenes(MotivoErrorOrdenes.DatosInvalidos, "Selecciona un cliente activo y un vehículo activo que le pertenezca.");
            if (s.KmIngreso!.Value < vehiculo.KilometrajeActual)
                throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "El kilometraje no puede disminuir. Último registrado: " + vehiculo.KilometrajeActual + ".");
            var abierta = await db.OrdenesTrabajo.AsNoTracking().Where(o => o.VehiculoId == vehiculo.Id
                && o.Estado != ReglasOrdenes.Entregada && o.Estado != ReglasOrdenes.Cancelada).Select(o => o.Numero).FirstOrDefaultAsync(ct);
            if (abierta is not null)
                throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "El vehículo ya tiene la orden abierta " + abierta + ".");
            var orden = new OrdenTrabajo
            {
                Numero = await SiguienteNumeroAsync(ct),
                ClienteId = cliente.Id,
                VehiculoId = vehiculo.Id,
                MecanicoId = s.MecanicoId,
                CreadaPorId = autor.Id,
                Estado = ReglasOrdenes.Recibida,
                Motivo = s.Motivo,
                KmIngreso = s.KmIngreso.Value,
                FechaCreacion = reloj.GetUtcNow().UtcDateTime
            };
            db.OrdenesTrabajo.Add(orden);
            await db.SaveChangesAsync(ct);
            int actualizados = await db.Vehiculos.Where(v => v.Id == vehiculo.Id)
                .ExecuteUpdateAsync(p => p.SetProperty(v => v.KilometrajeActual, orden.KmIngreso), ct);
            if (actualizados != 1) throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "El vehículo cambió durante el alta.");
            Registrar(orden.Id, autor.Id, "Crear orden de trabajo", $"Orden {orden.Numero} recibida. Cliente: {cliente.Id}; vehículo: {vehiculo.Id}; km: {orden.KmIngreso}.");
            return orden.Id;
        }, ct);

    // Asigna un mecánico activo y registra el cambio de asignación.
    public Task<OrdenConsulta> AsignarAsync(int id, AsignarMecanicoSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, s.MecanicoId, async autor =>
        {
            ExigirRecepcion(autor);
            var orden = await CargarAsync(id, autor, ct);
            await ExigirEditableAsync(orden, ct);
            await ExigirMecanicoAsync(s.MecanicoId!.Value, ct);
            if (orden.MecanicoId != s.MecanicoId)
            {
                int? anterior = orden.MecanicoId; orden.MecanicoId = s.MecanicoId;
                Registrar(id, autor.Id, "Asignar mecánico", $"Mecánico anterior: {anterior?.ToString(CultureInfo.InvariantCulture) ?? "sin asignar"}; actual: {s.MecanicoId}.");
            }
            return id;
        }, ct);

    // Valida la transición y exige una factura vigente pagada para entregar la orden.
    public Task<OrdenConsulta> CambiarEstadoAsync(int id, CambiarEstadoOrdenSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, null, async autor =>
        {
            var orden = await CargarAsync(id, autor, ct);
            if (s.Estado is ReglasOrdenes.Cancelada or ReglasOrdenes.Entregada) ExigirRecepcion(autor);
            else ExigirTecnico(autor);
            if (orden.Estado == s.Estado)
            {
                if (s.Estado == ReglasOrdenes.Cancelada && orden.MotivoCancelacion != s.MotivoCancelacion)
                    throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La cancelación ya está confirmada con otro motivo.");
                return id; // Repetición exacta: no cambia fecha ni duplica bitácora.
            }
            if (ReglasOrdenes.Cerrada(orden.Estado) || !ReglasOrdenes.TransicionValida(orden.Estado, s.Estado))
                throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La transición de " + orden.Estado + " a " + s.Estado + " no está permitida.");
            if (s.Estado == ReglasOrdenes.Entregada)
            {
                string? estadoFactura = await db.Facturas.AsNoTracking().Where(f => f.OrdenId == id && f.Estado != "Anulada")
                    .Select(f => f.Estado).SingleOrDefaultAsync(ct);
                if (estadoFactura != "Pagada")
                    throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La entrega requiere una factura vigente Pagada.");
                orden.FechaEntrega = reloj.GetUtcNow().UtcDateTime;
            }
            else
            {
                await ExigirEditableAsync(orden, ct);
                if (s.Estado == ReglasOrdenes.ListaParaEntrega)
                {
                    if (!await db.OrdenesDetalle.AnyAsync(l => l.OrdenId == id, ct))
                        throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La orden necesita al menos una línea antes de estar lista.");
                    await ExigirImportesFacturablesAsync(id, ct, motivo: MotivoErrorOrdenes.Conflicto);
                }
                if (s.Estado == ReglasOrdenes.Cancelada) orden.MotivoCancelacion = s.MotivoCancelacion;
            }
            string anterior = orden.Estado; orden.Estado = s.Estado;
            Registrar(id, autor.Id, "Cambiar estado de orden", $"Estado anterior: {anterior}; actual: {s.Estado}." +
                (s.Estado == ReglasOrdenes.Cancelada ? " Motivo: " + s.MotivoCancelacion : string.Empty));
            if (s.Estado == ReglasOrdenes.Entregada)
            {
                await db.SaveChangesAsync(ct);
                await new AlertasRepositorio(db, reloj).AlEntregarAsync(orden.VehiculoId, id, ct);
            }
            return id;
        }, ct);

    // Guarda las observaciones del diagnóstico y agrega los códigos OBD nuevos.
    public Task<OrdenConsulta> GuardarDiagnosticoAsync(int id, GuardarDiagnosticoSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, null, async autor =>
        {
            var orden = await ExigirTrabajoAsync(id, autor, ct);
            int[] actuales = await db.OrdenesCodigosOBD.Where(v => v.OrdenId == id).Select(v => v.CodigoObdId).ToArrayAsync(ct);
            int[] nuevos = s.CodigosObdIds!.Except(actuales).ToArray();
            if (nuevos.Length > 0 && await db.CodigosOBD.CountAsync(c => nuevos.Contains(c.Id) && c.Activo, ct) != nuevos.Length)
                throw new ErrorOrdenes(MotivoErrorOrdenes.DatosInvalidos, "Los nuevos códigos OBD deben existir y estar activos.");
            bool cambia = orden.ObservacionesDiagnostico != s.Observaciones || nuevos.Length > 0;
            if (cambia)
            {
                orden.ObservacionesDiagnostico = s.Observaciones;
                foreach (int codigoId in nuevos) db.OrdenesCodigosOBD.Add(new OrdenCodigoOBD { OrdenId = id, CodigoObdId = codigoId });
                Registrar(id, autor.Id, "Guardar diagnóstico", "Observaciones actualizadas; códigos OBD agregados: " + nuevos.Length + ". Vínculos previos conservados.");
            }
            return id;
        }, ct);

    // Valida el tipo de servicio y los importes antes de agregar la línea.
    public Task<OrdenConsulta> CrearLineaAsync(int id, GuardarLineaOrdenSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, null, async autor =>
        {
            await ExigirTrabajoAsync(id, autor, ct);
            await ExigirTipoServicioAsync(s.TipoServicioId, null, ct);
            await ExigirImportesFacturablesAsync(id, ct, propuesta: s);
            var linea = new OrdenDetalle { OrdenId = id };
            Aplicar(linea, s); db.OrdenesDetalle.Add(linea);
            await db.SaveChangesAsync(ct);
            Registrar(id, autor.Id, "Agregar línea de orden", "Línea " + linea.Id + " agregada; tipo: " + linea.Tipo + ".");
            return id;
        }, ct);

    // Comprueba que la línea pertenezca a la orden antes de editarla.
    public Task<OrdenConsulta> EditarLineaAsync(int id, int lineaId, GuardarLineaOrdenSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, null, async autor =>
        {
            await ExigirTrabajoAsync(id, autor, ct);
            var linea = await db.OrdenesDetalle.SingleOrDefaultAsync(l => l.Id == lineaId && l.OrdenId == id, ct)
                ?? throw new ErrorOrdenes(MotivoErrorOrdenes.NoEncontrado, "La línea no pertenece a esta orden.");
            await db.Entry(linea).ReloadAsync(ct);
            await ExigirTipoServicioAsync(s.TipoServicioId, linea.TipoServicioId, ct);
            await ExigirImportesFacturablesAsync(id, ct, propuesta: s, excluirLineaId: lineaId);
            if ((linea.Tipo, linea.TipoServicioId, linea.Descripcion, linea.Cantidad, linea.PrecioUnitario)
                != (s.Tipo, s.TipoServicioId, s.Descripcion, s.Cantidad!.Value, s.PrecioUnitario!.Value))
            {
                Aplicar(linea, s);
                Registrar(id, autor.Id, "Editar línea de orden", "Línea " + lineaId + " actualizada.");
            }
            return id;
        }, ct);

    // Valida al autor y usa bloqueos para confirmar la escritura en una transacción.
    private async Task<OrdenConsulta> EscribirAsync(int autorId, int? cuentaAdicional, Func<UsuarioConsulta, Task<int>> cambiar, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            foreach (string recurso in new[] { "PitStop.M1.Administracion", "PitStop.M2.Clientes", "PitStop.M2.Vehiculos", "PitStop.M3.Ordenes" })
                await EscrituraAdministrativa.BloquearAsync(db, recurso, ct);
            foreach (int cuenta in new[] { autorId, cuentaAdicional ?? autorId }.Distinct().OrderBy(x => x))
                await AccesoCuentaRepositorio.BloquearCuentaAsync(db, cuenta, ct);
            var autor = await usuarios.ObtenerAsync(autorId, ct);
            if (autor is null || !autor.Activo || autor.Rol is not ("Administrador" or "Recepcionista" or "Mecánico"))
                throw new ErrorOrdenes(MotivoErrorOrdenes.SinPermiso, "Se requiere una cuenta activa autorizada para operar órdenes.");
            int id = await cambiar(autor);
            await db.SaveChangesAsync(ct);
            var resultado = await ObtenerInternoAsync(id, autor.Id, autor.Rol, ct)
                ?? throw new InvalidOperationException("No se pudo consultar la orden confirmada dentro de la transacción.");
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            db.ChangeTracker.Clear();
            if (error is DbUpdateException duplicado && EscrituraAdministrativa.EsDuplicado(duplicado))
                throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La escritura coincide con otra orden o asociación. Consulta antes de reintentar.");
            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "Otra operación está en curso. Consulta antes de reintentar.");
            throw;
        }
    }

    // Carga la orden y comprueba que esté asignada al mecánico que la solicita.
    private async Task<OrdenTrabajo> CargarAsync(int id, UsuarioConsulta autor, CancellationToken ct)
    {
        var orden = await db.OrdenesTrabajo.SingleOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new ErrorOrdenes(MotivoErrorOrdenes.NoEncontrado, "No se encontró la orden.");
        await db.Entry(orden).ReloadAsync(ct);
        if (autor.Rol == "Mecánico" && orden.MecanicoId != autor.Id)
            throw new ErrorOrdenes(MotivoErrorOrdenes.NoEncontrado, "No se encontró la orden.");
        return orden;
    }

    // Bloquea la edición de órdenes cerradas o con factura emitida.
    private async Task ExigirEditableAsync(OrdenTrabajo orden, CancellationToken ct)
    {
        // RN-06: una factura emitida, incluso anulada, no desbloquea el contenido automáticamente.
        if (ReglasOrdenes.Cerrada(orden.Estado) || await db.Facturas.AnyAsync(f => f.OrdenId == orden.Id, ct))
            throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "La orden está cerrada o tiene una factura emitida; su contenido no se modifica.");
    }
    // Comprueba los permisos técnicos y el estado de la orden antes de editar.
    private async Task<OrdenTrabajo> ExigirTrabajoAsync(int id, UsuarioConsulta autor, CancellationToken ct)
    {
        ExigirTecnico(autor);
        var orden = await CargarAsync(id, autor, ct);
        await ExigirEditableAsync(orden, ct);
        if (!ReglasOrdenes.EnTrabajo(orden.Estado))
            throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "El diagnóstico y las líneas solo se modifican en diagnóstico o reparación.");
        return orden;
    }
    private static void ExigirRecepcion(UsuarioConsulta autor)
    {
        if (autor.Rol is not ("Administrador" or "Recepcionista"))
            throw new ErrorOrdenes(MotivoErrorOrdenes.SinPermiso, "Esta operación corresponde a Administración o Recepción.");
    }
    private static void ExigirTecnico(UsuarioConsulta autor)
    {
        if (autor.Rol is not ("Administrador" or "Mecánico"))
            throw new ErrorOrdenes(MotivoErrorOrdenes.SinPermiso, "Esta operación corresponde a Administración o al mecánico asignado.");
    }
    // Comprueba que la cuenta esté activa y tenga el rol de Mecánico.
    private async Task ExigirMecanicoAsync(int id, CancellationToken ct)
    {
        var mecanico = await usuarios.ObtenerAsync(id, ct);
        if (mecanico is null || !mecanico.Activo || mecanico.Rol != "Mecánico")
            throw new ErrorOrdenes(MotivoErrorOrdenes.DatosInvalidos, "Selecciona un mecánico existente y activo.");
    }
    // Verifica el tipo de servicio en el catálogo cuando cambia.
    private async Task ExigirTipoServicioAsync(int? nuevo, int? anterior, CancellationToken ct)
    {
        if (nuevo.HasValue && nuevo != anterior && await catalogos.ObtenerTipoAsync(nuevo.Value, ct) is null)
            throw new ErrorOrdenes(MotivoErrorOrdenes.DatosInvalidos, "Selecciona un tipo de servicio existente y activo.");
    }
    // Comprueba que el subtotal con la línea propuesta pueda facturarse.
    private async Task ExigirImportesFacturablesAsync(int ordenId, CancellationToken ct,
        GuardarLineaOrdenSolicitud? propuesta = null, int? excluirLineaId = null,
        MotivoErrorOrdenes motivo = MotivoErrorOrdenes.DatosInvalidos)
    {
        // Factura usa DECIMAL(12,2). IVA configurable entre 0 y 100 %: el subtotal
        // debe caber incluso con el máximo permitido, sin congelar aquí el IVA real.
        // Se reserva capacidad; no se cobra ni se aplica un IVA del 100 % a la orden.
        decimal limite = decimal.Floor(ReglasOrdenes.MaximoDecimal / 2m * 100m) / 100m;
        decimal subtotal = 0m;
        var lineas = await db.OrdenesDetalle.AsNoTracking()
            .Where(l => l.OrdenId == ordenId && (!excluirLineaId.HasValue || l.Id != excluirLineaId.Value))
            .Select(l => new { l.Cantidad, l.PrecioUnitario }).ToArrayAsync(ct);
        foreach (var l in lineas) Acumular(ReglasOrdenes.TotalLinea(l.Cantidad, l.PrecioUnitario));
        if (propuesta is not null)
            Acumular(ReglasOrdenes.TotalLinea(propuesta.Cantidad!.Value, propuesta.PrecioUnitario!.Value));

        void Acumular(decimal totalLinea)
        {
            // Comprobar antes de sumar evita desbordar y mantiene toda la escritura atómica.
            if (totalLinea < 0 || totalLinea > limite - subtotal)
                throw new ErrorOrdenes(motivo, "El subtotal de la orden supera el máximo admitido de " +
                    limite.ToString("0.00", CultureInfo.InvariantCulture) + ". Corrige cantidades o precios.");
            subtotal += totalLinea;
        }
    }

    private static void Aplicar(OrdenDetalle linea, GuardarLineaOrdenSolicitud s)
    {
        linea.Tipo = s.Tipo; linea.TipoServicioId = s.TipoServicioId; linea.Descripcion = s.Descripcion;
        linea.Cantidad = s.Cantidad!.Value; linea.PrecioUnitario = s.PrecioUnitario!.Value;
    }
    private void Registrar(int id, int autorId, string accion, string detalle) => db.Bitacoras.Add(new Bitacora
    {
        UsuarioId = autorId,
        Entidad = "OrdenTrabajo",
        EntidadId = id,
        Accion = accion,
        Detalle = detalle,
        Fecha = reloj.GetUtcNow().UtcDateTime
    });
    // Calcula el siguiente número consecutivo con el prefijo OT-.
    private async Task<string> SiguienteNumeroAsync(CancellationToken ct)
    {
        // EscribirAsync ya tomó el bloqueo exclusivo M3.Ordenes y la transacción.
        long maximo = await db.Database.SqlQuery<long>($"""
            SELECT COALESCE(MAX(TRY_CONVERT(bigint,SUBSTRING([Numero],4,17))),CONVERT(bigint,0)) AS [Value]
            FROM [dbo].[OrdenesTrabajo] WHERE LEFT([Numero],3)='OT-' AND LEN([Numero])>3
              AND SUBSTRING([Numero],4,17) NOT LIKE '%[^0-9]%'
            """).SingleAsync(ct);
        if (maximo >= 99999999999999999L)
            throw new ErrorOrdenes(MotivoErrorOrdenes.Conflicto, "Se agotó la numeración disponible de órdenes.");
        return "OT-" + (maximo + 1).ToString("D6", CultureInfo.InvariantCulture);
    }

    // Filtra las órdenes según el rol y la relación del usuario con cada orden.
    private IQueryable<OrdenTrabajo> Visibles(int usuarioId, string rol)
    {
        var q = db.OrdenesTrabajo.AsNoTracking();

        return rol switch
        {
            "Administrador" or "Recepcionista" => q,

            "Mecánico" => q.Where(o => o.MecanicoId == usuarioId),

            "Cliente" => q.Where(o => db.Clientes.Any(c =>
                c.Id == o.ClienteId &&
                c.Activo &&
                c.UsuarioId == usuarioId)),

            _ => q.Where(o => false)
        };
    }
    // Consulta una orden visible y carga sus líneas y códigos OBD.
    public Task<OrdenConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default) =>
        LeerAsync(() => ObtenerInternoAsync(id, usuarioId, rol, ct), ct);

    private async Task<OrdenConsulta?> ObtenerInternoAsync(int id, int usuarioId, string rol, CancellationToken ct)
    {
        var orden = await Visibles(usuarioId, rol).Where(o => o.Id == id).Select(Campos).SingleOrDefaultAsync(ct);
        if (orden is null) return null;
        await CargarDetallesAsync(new[] { orden }, ct);
        return orden;
    }
    // Carga el contenido de una página en dos consultas; también se usa en el detalle de M3.
    private async Task CargarDetallesAsync(OrdenConsulta[] ordenes, CancellationToken ct)
    {
        if (ordenes.Length == 0) return;
        int[] ids = ordenes.Select(o => o.Id).ToArray();
        var lineas = await db.OrdenesDetalle.AsNoTracking().Where(l => ids.Contains(l.OrdenId)).OrderBy(l => l.Id)
            .Select(l => new {
                l.OrdenId,
                Linea = new LineaOrdenConsulta
                {
                    Id = l.Id,
                    Tipo = l.Tipo,
                    TipoServicioId = l.TipoServicioId,
                    Descripcion = l.Descripcion,
                    Cantidad = l.Cantidad,
                    PrecioUnitario = l.PrecioUnitario
                }
            }).ToArrayAsync(ct);
        var codigos = await (from vinculo in db.OrdenesCodigosOBD.AsNoTracking()
                             join c in db.CodigosOBD.AsNoTracking() on vinculo.CodigoObdId equals c.Id
                             where ids.Contains(vinculo.OrdenId)
                             orderby c.Codigo, c.Id
                             select new
                             {
                                 vinculo.OrdenId,
                                 Codigo = new CodigoObdConsulta
                                 {
                                     Id = c.Id,
                                     Codigo = c.Codigo,
                                     Descripcion = c.Descripcion,
                                     Sistema = c.Sistema,
                                     CausasProbables = c.CausasProbables,
                                     Gravedad = c.Gravedad,
                                     Activo = c.Activo
                                 }
                             }).ToArrayAsync(ct);
        var lineasPorOrden = lineas.ToLookup(l => l.OrdenId, l => l.Linea);
        var codigosPorOrden = codigos.ToLookup(c => c.OrdenId, c => c.Codigo);
        foreach (var orden in ordenes)
        {
            orden.Detalles = lineasPorOrden[orden.Id].ToArray();
            orden.CodigosObd = codigosPorOrden[orden.Id].ToArray();
        }
    }

    // Consulta el historial de órdenes entregadas del vehículo con filtros y paginación.
    public Task<PaginaHistorial> HistorialAsync(int vehiculoId, ConsultaHistorialSolicitud s, int usuarioId, string rol, CancellationToken ct = default) =>
        LeerAsync(async () =>
        {
            var propias = Visibles(usuarioId, rol).Where(o => o.VehiculoId == vehiculoId);
            // El dueño anterior conserva sus servicios; no se consulta ni publica la ficha del nuevo.
            // El dueño actual sin servicios puede consultar una página vacía de su vehículo.
            if (!await propias.AnyAsync(ct) && await vehiculos.ObtenerAsync(vehiculoId, usuarioId, rol, ct) is null)
                throw new ErrorOrdenes(MotivoErrorOrdenes.NoEncontrado, "El vehículo no existe o no está disponible para esta cuenta.");
            var q = propias.Where(o => o.Estado == ReglasOrdenes.Entregada && o.FechaEntrega.HasValue);
            if (s.FechaDesde is DateOnly desde)
            {
                DateTime inicio = desde.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                q = q.Where(o => o.FechaEntrega >= inicio);
            }
            if (s.FechaHasta is DateOnly hasta)
            {
                DateTime fin = hasta.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
                q = q.Where(o => o.FechaEntrega <= fin);
            }
            int total = await q.CountAsync(ct); long salto = ((long)s.Pagina - 1) * s.TamanoPagina;
            OrdenConsulta[] filas = Array.Empty<OrdenConsulta>();
            if (salto < total)
            {
                filas = await q.OrderByDescending(o => o.FechaEntrega).ThenByDescending(o => o.Id)
                    .Skip((int)salto).Take(s.TamanoPagina).Select(Campos).ToArrayAsync(ct);
                await CargarDetallesAsync(filas, ct);
            }
            return new PaginaHistorial
            {
                VehiculoId = vehiculoId,
                Elementos = filas,
                Pagina = s.Pagina,
                TamanoPagina = s.TamanoPagina,
                TotalRegistros = total,
                TotalPaginas = (int)((total + (long)s.TamanoPagina - 1) / s.TamanoPagina)
            };
        }, ct);

    // Filtra y pagina las órdenes visibles, ordenadas por fecha de creación.
    public Task<PaginaOrdenes> ListarAsync(ConsultaOrdenesSolicitud s, int usuarioId, string rol, CancellationToken ct = default) =>
        LeerAsync(async () =>
        {
            var q = Visibles(usuarioId, rol);
            if (!string.IsNullOrEmpty(s.Estado)) q = q.Where(o => o.Estado == s.Estado);
            if (s.ClienteId is int clienteId) q = q.Where(o => o.ClienteId == clienteId);
            if (s.MecanicoId is int mecanicoId) q = q.Where(o => o.MecanicoId == mecanicoId);
            if (!string.IsNullOrEmpty(s.Placa)) q = q.Where(o => db.Vehiculos.Any(v => v.Id == o.VehiculoId && v.Placa.Contains(s.Placa)));
            if (s.FechaDesde is DateOnly desde)
            {
                DateTime inicio = desde.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                q = q.Where(o => o.FechaCreacion >= inicio);
            }
            if (s.FechaHasta is DateOnly hasta)
            {
                DateTime fin = hasta.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
                q = q.Where(o => o.FechaCreacion <= fin);
            }
            int total = await q.CountAsync(ct); long salto = ((long)s.Pagina - 1) * s.TamanoPagina;
            OrdenConsulta[] filas = Array.Empty<OrdenConsulta>();
            if (salto < total) filas = await q.OrderByDescending(o => o.FechaCreacion).ThenByDescending(o => o.Id)
                .Skip((int)salto).Take(s.TamanoPagina).Select(Campos).ToArrayAsync(ct);
            return new PaginaOrdenes
            {
                Elementos = filas,
                Pagina = s.Pagina,
                TamanoPagina = s.TamanoPagina,
                TotalRegistros = total,
                TotalPaginas = (int)((total + (long)s.TamanoPagina - 1) / s.TamanoPagina)
            };
        }, ct);
    // Reutiliza la transacción actual o abre una transacción serializable para la consulta.
    private async Task<T> LeerAsync<T>(Func<Task<T>> leer, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await leer();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        T resultado = await leer(); await tx.CommitAsync(ct); return resultado;
    }
}
