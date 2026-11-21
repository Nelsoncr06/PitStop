using System;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Datos.Inicializacion;
using PitStop.Entidades.DTOs.Catalogos;
using PitStop.Entidades.Modelos;

// Gestiona los catálogos de códigos OBD y tipos de servicio de PitStop.
namespace PitStop.Datos.Repositorios;

public sealed class CatalogosRepositorio(PitStopDbContext db, TimeProvider reloj) : ICatalogosRepositorio
{
    // Proyecta los campos de cada catálogo directamente al DTO de consulta.
    private static readonly Expression<Func<CodigoOBD, CodigoObdConsulta>> CamposObd = x => new CodigoObdConsulta
    {
        Id = x.Id,
        Codigo = x.Codigo,
        Descripcion = x.Descripcion,
        Sistema = x.Sistema,
        CausasProbables = x.CausasProbables,
        Gravedad = x.Gravedad,
        Activo = x.Activo
    };

    private static readonly Expression<Func<TipoServicio, TipoServicioConsulta>> CamposTipo = x => new TipoServicioConsulta
    {
        Id = x.Id,
        Nombre = x.Nombre,
        Categoria = x.Categoria,
        PrecioBase = x.PrecioBase,
        IntervaloKm = x.IntervaloKm,
        IntervaloMeses = x.IntervaloMeses,
        Activo = x.Activo
    };

    public Task<CodigoObdConsulta> CrearCodigoAsync(
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            await CodigoDisponibleAsync(s.Codigo, 0, ct);
            var x = new CodigoOBD { Activo = true };
            Aplicar(x, s);
            db.CodigosOBD.Add(x);

            // Guarda primero el código para obtener su ID antes de registrarlo en la bitácora.
            await db.SaveChangesAsync(ct);
            Registrar("CodigoOBD", x.Id, autorId, "Crear código OBD");
            return Ficha(x);
        }, ct);

    public Task<CodigoObdConsulta> EditarCodigoAsync(
        int id,
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            var x = await CargarCodigoAsync(id, ct);
            await CodigoDisponibleAsync(s.Codigo, id, ct);

            if ((x.Codigo, x.Descripcion, x.Sistema, x.CausasProbables, x.Gravedad)
                != (s.Codigo, s.Descripcion, s.Sistema, s.CausasProbables, s.Gravedad))
            {
                Aplicar(x, s);
                Registrar("CodigoOBD", id, autorId, "Editar código OBD");
            }

            return Ficha(x);
        }, ct);

    public async Task InactivarCodigoAsync(int id, int autorId, CancellationToken ct = default)
    {
        await EscribirAsync(autorId, async () =>
        {
            var x = await CargarCodigoAsync(id, ct);
            if (x.Activo)
            {
                x.Activo = false;
                Registrar("CodigoOBD", id, autorId, "Inactivar código OBD");
            }

            return id;
        }, ct);
    }

    public Task<CodigoObdConsulta?> ObtenerCodigoAsync(int id, CancellationToken ct = default) =>
        db.CodigosOBD
            .AsNoTracking()
            .Where(x => x.Id == id && x.Activo)
            .Select(CamposObd)
            .SingleOrDefaultAsync(ct);

    public async Task<PaginaCatalogo<CodigoObdConsulta>> ListarCodigosAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default)
    {
        // Cuenta los registros y recupera la página dentro de la misma transacción serializable.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var q = db.CodigosOBD.AsNoTracking().Where(x => x.Activo);

        if (!string.IsNullOrEmpty(s.Busqueda))
        {
            string texto = s.Busqueda, codigo = texto.ToUpperInvariant();
            q = q.Where(x => x.Codigo.Contains(codigo) || x.Descripcion.Contains(texto));
        }

        var pagina = await PaginarAsync(q.OrderBy(x => x.Codigo).ThenBy(x => x.Id).Select(CamposObd), s, ct);
        await tx.CommitAsync(ct);
        return pagina;
    }

    public Task<ResultadoInicializacionObd> InicializarObdAsync(int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            var nuevas = new System.Collections.Generic.List<CodigoOBD>();
            int existentes = 0;

            foreach (var s in CatalogoObdInicial.Obtener())
            {
                // La existencia incluye inactivos: no reactivar ni sobrescribir decisiones del administrador.
                if (await db.CodigosOBD.AnyAsync(x => x.Codigo == s.Codigo, ct))
                {
                    existentes++;
                    continue;
                }

                var x = new CodigoOBD { Activo = true };
                Aplicar(x, s);
                nuevas.Add(x);
                db.CodigosOBD.Add(x);
            }

            await db.SaveChangesAsync(ct);
            foreach (var x in nuevas)
                Registrar("CodigoOBD", x.Id, autorId, "Crear código OBD");

            return new ResultadoInicializacionObd
            {
                CodigosCreados = nuevas.Count,
                CodigosExistentes = existentes
            };
        }, ct);

    public Task<TipoServicioConsulta> CrearTipoAsync(
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            await NombreDisponibleAsync(s.Nombre, 0, ct);
            var x = new TipoServicio { Activo = true };
            Aplicar(x, s);
            db.TiposServicio.Add(x);
            await db.SaveChangesAsync(ct);
            Registrar("TipoServicio", x.Id, autorId, "Crear tipo de servicio");
            return Ficha(x);
        }, ct);

    public Task<TipoServicioConsulta> EditarTipoAsync(
        int id,
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            var x = await CargarTipoAsync(id, ct);
            await NombreDisponibleAsync(s.Nombre, id, ct);

            // Registra la edición en la bitácora solo cuando cambia algún dato.
            if ((x.Nombre, x.Categoria, x.PrecioBase, x.IntervaloKm, x.IntervaloMeses)
                != (s.Nombre, s.Categoria, s.PrecioBase!.Value, s.IntervaloKm, s.IntervaloMeses))
            {
                Aplicar(x, s);
                Registrar("TipoServicio", id, autorId, "Editar tipo de servicio");
            }

            return Ficha(x);
        }, ct);

    public async Task InactivarTipoAsync(int id, int autorId, CancellationToken ct = default)
    {
        await EscribirAsync(autorId, async () =>
        {
            var x = await CargarTipoAsync(id, ct);
            if (x.Activo)
            {
                x.Activo = false;
                Registrar("TipoServicio", id, autorId, "Inactivar tipo de servicio");
            }

            return id;
        }, ct);
    }

    public Task<TipoServicioConsulta?> ObtenerTipoAsync(int id, CancellationToken ct = default) =>
        db.TiposServicio
            .AsNoTracking()
            .Where(x => x.Id == id && x.Activo)
            .Select(CamposTipo)
            .SingleOrDefaultAsync(ct);

    public async Task<PaginaCatalogo<TipoServicioConsulta>> ListarTiposAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var q = db.TiposServicio.AsNoTracking().Where(x => x.Activo);

        if (!string.IsNullOrEmpty(s.Busqueda))
        {
            string texto = s.Busqueda;
            q = q.Where(x => x.Nombre.Contains(texto));
        }

        var pagina = await PaginarAsync(q.OrderBy(x => x.Nombre).ThenBy(x => x.Id).Select(CamposTipo), s, ct);
        await tx.CommitAsync(ct);
        return pagina;
    }

    private static async Task<PaginaCatalogo<T>> PaginarAsync<T>(
        IQueryable<T> q,
        ConsultaCatalogoSolicitud s,
        CancellationToken ct)
    {
        int total = await q.CountAsync(ct);

        // Calcula el desplazamiento como long. Si alcanza o supera el total, la página queda vacía.
        long salto = ((long)s.Pagina - 1) * s.TamanoPagina;
        T[] elementos = Array.Empty<T>();
        if (salto < total)
            elementos = await q.Skip((int)salto).Take(s.TamanoPagina).ToArrayAsync(ct);

        return new PaginaCatalogo<T>
        {
            Elementos = elementos,
            Pagina = s.Pagina,
            TamanoPagina = s.TamanoPagina,
            TotalRegistros = total,
            TotalPaginas = (int)((total + (long)s.TamanoPagina - 1) / s.TamanoPagina)
        };
    }

    // Valida al autor y confirma el cambio del catálogo junto con su entrada en la bitácora.
    private async Task<T> EscribirAsync<T>(int autorId, Func<Task<T>> cambiar, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // Coordina las escrituras con la administración de roles y cuentas existente.
            await EscrituraAdministrativa.BloquearAsync(db, "PitStop.M1.Administracion", ct);
            await AccesoCuentaRepositorio.BloquearCuentaAsync(db, autorId, ct);

            // Consulta el rol actual del autor después de tomar los bloqueos.
            var roles = await (
                from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where u.Id == autorId && u.Activo
                select r.Name).ToArrayAsync(ct);

            if (autorId <= 0 || roles.Length != 1 || roles[0] != "Administrador")
                throw new ErrorCatalogos(MotivoErrorCatalogos.SinPermiso, "Se requiere un administrador activo.");

            T resultado = await cambiar();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            // Descarta las entidades rastreadas tras una escritura fallida.
            db.ChangeTracker.Clear();

            if (error is DbUpdateException repetido && EscrituraAdministrativa.EsDuplicado(repetido))
                throw new ErrorCatalogos(MotivoErrorCatalogos.Conflicto, "El código o nombre ya está registrado.");

            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorCatalogos(MotivoErrorCatalogos.Conflicto, "Otra operación está en curso. Consulta antes de reintentar.");

            throw;
        }
    }

    private async Task<CodigoOBD> CargarCodigoAsync(int id, CancellationToken ct)
    {
        var x = await db.CodigosOBD.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ErrorCatalogos(MotivoErrorCatalogos.NoEncontrado, "No se encontró el código OBD.");
        await db.Entry(x).ReloadAsync(ct);
        return x;
    }

    private async Task<TipoServicio> CargarTipoAsync(int id, CancellationToken ct)
    {
        var x = await db.TiposServicio.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ErrorCatalogos(MotivoErrorCatalogos.NoEncontrado, "No se encontró el tipo de servicio.");
        await db.Entry(x).ReloadAsync(ct);
        return x;
    }

    // Las comprobaciones de duplicados incluyen registros inactivos y excluyen el ID editado.
    private async Task CodigoDisponibleAsync(string codigo, int id, CancellationToken ct)
    {
        if (await db.CodigosOBD.AnyAsync(x => x.Id != id && x.Codigo == codigo, ct))
            throw new ErrorCatalogos(MotivoErrorCatalogos.Conflicto, "El código OBD ya está registrado.");
    }

    private async Task NombreDisponibleAsync(string nombre, int id, CancellationToken ct)
    {
        if (await db.TiposServicio.AnyAsync(x => x.Id != id && x.Nombre == nombre, ct))
            throw new ErrorCatalogos(MotivoErrorCatalogos.Conflicto, "El nombre del servicio ya está registrado.");
    }

    private void Registrar(string entidad, int id, int autorId, string accion) =>
        db.Bitacoras.Add(new Bitacora
        {
            UsuarioId = autorId,
            Entidad = entidad,
            EntidadId = id,
            Accion = accion,
            Detalle = "Cambio administrativo del catálogo.",
            Fecha = reloj.GetUtcNow().UtcDateTime
        });

    private static void Aplicar(CodigoOBD x, CodigoObdSolicitud s)
    {
        x.Codigo = s.Codigo;
        x.Descripcion = s.Descripcion;
        x.Sistema = s.Sistema;
        x.CausasProbables = s.CausasProbables;
        x.Gravedad = s.Gravedad;
    }

    private static void Aplicar(TipoServicio x, TipoServicioSolicitud s)
    {
        x.Nombre = s.Nombre;
        x.Categoria = s.Categoria;
        x.PrecioBase = s.PrecioBase!.Value;
        x.IntervaloKm = s.IntervaloKm;
        x.IntervaloMeses = s.IntervaloMeses;
    }

    private static CodigoObdConsulta Ficha(CodigoOBD x) => new()
    {
        Id = x.Id,
        Codigo = x.Codigo,
        Descripcion = x.Descripcion,
        Sistema = x.Sistema,
        CausasProbables = x.CausasProbables,
        Gravedad = x.Gravedad,
        Activo = x.Activo
    };

    private static TipoServicioConsulta Ficha(TipoServicio x) => new()
    {
        Id = x.Id,
        Nombre = x.Nombre,
        Categoria = x.Categoria,
        PrecioBase = x.PrecioBase,
        IntervaloKm = x.IntervaloKm,
        IntervaloMeses = x.IntervaloMeses,
        Activo = x.Activo
    };
}