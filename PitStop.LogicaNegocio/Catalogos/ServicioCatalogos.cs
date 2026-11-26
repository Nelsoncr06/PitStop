using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Catalogos;

// Normaliza y valida los datos de los catálogos antes de enviarlos al repositorio.
namespace PitStop.LogicaNegocio.Catalogos;

public sealed class ServicioCatalogos(ICatalogosRepositorio repositorio) : IServicioCatalogos
{
    public Task<CodigoObdConsulta> CrearCodigoAsync(
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.CrearCodigoAsync(Normalizar(s), autorId, ct);
    }

    public Task<CodigoObdConsulta> EditarCodigoAsync(
        int id,
        CodigoObdSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Autor(autorId);
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.EditarCodigoAsync(id, Normalizar(s), autorId, ct);
    }

    public Task InactivarCodigoAsync(int id, int autorId, CancellationToken ct = default)
    {
        Autor(autorId);
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.InactivarCodigoAsync(id, autorId, ct);
    }

    public Task<CodigoObdConsulta?> ObtenerCodigoAsync(int id, CancellationToken ct = default)
    {
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.ObtenerCodigoAsync(id, ct);
    }

    public Task<PaginaCatalogo<CodigoObdConsulta>> ListarCodigosAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        return repositorio.ListarCodigosAsync(Normalizar(s, true), ct);
    }

    public Task<ResultadoInicializacionObd> InicializarObdAsync(int autorId, CancellationToken ct = default)
    {
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.InicializarObdAsync(autorId, ct);
    }

    public Task<TipoServicioConsulta> CrearTipoAsync(
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.CrearTipoAsync(Normalizar(s), autorId, ct);
    }

    public Task<TipoServicioConsulta> EditarTipoAsync(
        int id,
        TipoServicioSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Autor(autorId);
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.EditarTipoAsync(id, Normalizar(s), autorId, ct);
    }

    public Task InactivarTipoAsync(int id, int autorId, CancellationToken ct = default)
    {
        Autor(autorId);
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.InactivarTipoAsync(id, autorId, ct);
    }

    public Task<TipoServicioConsulta?> ObtenerTipoAsync(int id, CancellationToken ct = default)
    {
        Id(id);
        ct.ThrowIfCancellationRequested();

        return repositorio.ObtenerTipoAsync(id, ct);
    }

    public Task<PaginaCatalogo<TipoServicioConsulta>> ListarTiposAsync(
        ConsultaCatalogoSolicitud s,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        return repositorio.ListarTiposAsync(Normalizar(s, false), ct);
    }

    // Quita los espacios de los extremos y convierte el código OBD a mayúsculas.
    private static CodigoObdSolicitud Normalizar(CodigoObdSolicitud s)
    {
        ArgumentNullException.ThrowIfNull(s);

        var d = new CodigoObdSolicitud
        {
            Codigo = s.Codigo?.Trim().ToUpperInvariant() ?? string.Empty,
            Descripcion = s.Descripcion?.Trim() ?? string.Empty,
            Sistema = s.Sistema?.Trim() ?? string.Empty,
            CausasProbables = s.CausasProbables?.Trim() ?? string.Empty,
            Gravedad = s.Gravedad?.Trim() ?? string.Empty
        };

        Validar(d);
        return d;
    }

    private static TipoServicioSolicitud Normalizar(TipoServicioSolicitud s)
    {
        ArgumentNullException.ThrowIfNull(s);

        var d = new TipoServicioSolicitud
        {
            Nombre = s.Nombre?.Trim() ?? string.Empty,
            Categoria = s.Categoria?.Trim() ?? string.Empty,
            PrecioBase = s.PrecioBase,
            IntervaloKm = s.IntervaloKm,
            IntervaloMeses = s.IntervaloMeses
        };

        Validar(d);
        return d;
    }

    private static ConsultaCatalogoSolicitud Normalizar(ConsultaCatalogoSolicitud s, bool obd)
    {
        ArgumentNullException.ThrowIfNull(s);

        var d = new ConsultaCatalogoSolicitud
        {
            Busqueda = s.Busqueda?.Trim(),
            Pagina = s.Pagina,
            TamanoPagina = s.TamanoPagina
        };

        Validar(d);

        // Si se envía un filtro OBD, exige al menos dos caracteres después de quitar los espacios de los extremos.
        if (obd && s.Busqueda is not null && (d.Busqueda?.Length ?? 0) < 2)
            throw new ErrorCatalogos(
                MotivoErrorCatalogos.DatosInvalidos,
                "La búsqueda OBD requiere al menos dos caracteres.");

        return d;
    }

    // Reúne los mensajes de validación en un solo error del catálogo.
    private static void Validar(object datos)
    {
        var errores = new List<ValidationResult>();

        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, true))
            throw new ErrorCatalogos(
                MotivoErrorCatalogos.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));
    }

    private static void Autor(int id)
    {
        if (id <= 0)
            throw new ErrorCatalogos(MotivoErrorCatalogos.SinPermiso, "Se requiere una identidad válida.");
    }
    // Valida que el identificador sea positivo.
    private static void Id(int id)
    {
        if (id <= 0)
            throw new ErrorCatalogos(MotivoErrorCatalogos.DatosInvalidos, "El identificador debe ser positivo.");
    }
}