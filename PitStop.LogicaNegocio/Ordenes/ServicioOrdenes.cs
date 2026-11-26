using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Ordenes;

// Normaliza y valida las solicitudes de órdenes de trabajo antes de enviarlas al repositorio.
namespace PitStop.LogicaNegocio.Ordenes;

public sealed class ServicioOrdenes(IOrdenesRepositorio repositorio) : IServicioOrdenes
{
    public Task<OrdenConsulta> CrearAsync(
        CrearOrdenSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.CrearAsync(Validar(new CrearOrdenSolicitud
        {
            ClienteId = s.ClienteId,
            VehiculoId = s.VehiculoId,
            KmIngreso = s.KmIngreso,
            Motivo = s.Motivo?.Trim() ?? string.Empty,
            MecanicoId = s.MecanicoId
        }), autorId, ct);
    }

    public Task<OrdenConsulta?> ObtenerAsync(
        int id,
        int usuarioId,
        string rol,
        CancellationToken ct = default)
    {
        Id(id);
        Autor(usuarioId);
        ct.ThrowIfCancellationRequested();

        return repositorio.ObtenerAsync(id, usuarioId, rol, ct);
    }

    public Task<PaginaOrdenes> ListarAsync(
        ConsultaOrdenesSolicitud s,
        int usuarioId,
        string rol,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Autor(usuarioId);
        ct.ThrowIfCancellationRequested();

        // Omite los filtros de texto en blanco y convierte la placa a mayúsculas.
        return repositorio.ListarAsync(Validar(new ConsultaOrdenesSolicitud
        {
            Estado = TextoOpcional(s.Estado),
            Placa = TextoOpcional(s.Placa)?.ToUpperInvariant(),
            FechaDesde = s.FechaDesde,
            FechaHasta = s.FechaHasta,
            ClienteId = s.ClienteId,
            MecanicoId = s.MecanicoId,
            Pagina = s.Pagina,
            TamanoPagina = s.TamanoPagina
        }), usuarioId, rol, ct);
    }

    public Task<PaginaHistorial> HistorialAsync(
        int vehiculoId,
        ConsultaHistorialSolicitud s,
        int usuarioId,
        string rol,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Id(vehiculoId);
        Autor(usuarioId);
        ct.ThrowIfCancellationRequested();

        // Comprueba el rol antes de solicitar el historial del vehículo.
        if (rol is not ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
            throw new ErrorOrdenes(
                MotivoErrorOrdenes.SinPermiso,
                "El rol no está autorizado para consultar el historial.");

        return repositorio.HistorialAsync(vehiculoId, Validar(new ConsultaHistorialSolicitud
        {
            FechaDesde = s.FechaDesde,
            FechaHasta = s.FechaHasta,
            Pagina = s.Pagina,
            TamanoPagina = s.TamanoPagina
        }), usuarioId, rol, ct);
    }

    public Task<OrdenConsulta> AsignarAsync(
        int id,
        AsignarMecanicoSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Id(id);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.AsignarAsync(id, Validar(s), autorId, ct);
    }

    public Task<OrdenConsulta> CambiarEstadoAsync(
        int id,
        CambiarEstadoOrdenSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Id(id);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        // Recorta el estado y el motivo antes de validar la solicitud.
        return repositorio.CambiarEstadoAsync(id, Validar(new CambiarEstadoOrdenSolicitud
        {
            Estado = s.Estado?.Trim() ?? string.Empty,
            MotivoCancelacion = TextoOpcional(s.MotivoCancelacion)
        }), autorId, ct);
    }

    public Task<OrdenConsulta> GuardarDiagnosticoAsync(
        int id,
        GuardarDiagnosticoSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Id(id);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        // Crea una copia de la lista de códigos OBD cuando se incluye en la solicitud.
        return repositorio.GuardarDiagnosticoAsync(id, Validar(new GuardarDiagnosticoSolicitud
        {
            Observaciones = TextoOpcional(s.Observaciones),
            CodigosObdIds = s.CodigosObdIds?.ToList()
        }), autorId, ct);
    }

    public Task<OrdenConsulta> CrearLineaAsync(
        int id,
        GuardarLineaOrdenSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Id(id);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.CrearLineaAsync(id, Normalizar(s), autorId, ct);
    }

    public Task<OrdenConsulta> EditarLineaAsync(
        int id,
        int lineaId,
        GuardarLineaOrdenSolicitud s,
        int autorId,
        CancellationToken ct = default)
    {
        Id(id);
        Id(lineaId);
        Autor(autorId);
        ct.ThrowIfCancellationRequested();

        return repositorio.EditarLineaAsync(id, lineaId, Normalizar(s), autorId, ct);
    }

    // Aplica la misma normalización y validación al crear o editar una línea.
    private static GuardarLineaOrdenSolicitud Normalizar(GuardarLineaOrdenSolicitud s)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Validar(new GuardarLineaOrdenSolicitud
        {
            Tipo = s.Tipo?.Trim() ?? string.Empty,
            TipoServicioId = s.TipoServicioId,
            Descripcion = s.Descripcion?.Trim() ?? string.Empty,
            Cantidad = s.Cantidad,
            PrecioUnitario = s.PrecioUnitario
        });
    }

    // Reúne los mensajes de validación en un solo error del módulo de órdenes.
    private static T Validar<T>(T solicitud) where T : class
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), errores, true))
            throw new ErrorOrdenes(
                MotivoErrorOrdenes.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));

        return solicitud;
    }

    private static string? TextoOpcional(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static void Id(int id)
    {
        if (id <= 0)
            throw new ErrorOrdenes(MotivoErrorOrdenes.DatosInvalidos, "El identificador debe ser positivo.");
    }

    private static void Autor(int id)
    {
        if (id <= 0)
            throw new ErrorOrdenes(MotivoErrorOrdenes.SinPermiso, "Se requiere una identidad válida.");
    }
}