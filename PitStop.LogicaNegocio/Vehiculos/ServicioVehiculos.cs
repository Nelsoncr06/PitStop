using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Vehiculos;

namespace PitStop.LogicaNegocio.Vehiculos;

public sealed class ServicioVehiculos(IVehiculosRepositorio repositorio, TimeProvider reloj) : IServicioVehiculos
{
    public Task<VehiculoConsulta> CrearAsync(CrearVehiculoSolicitud s, int autorId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Identidad(autorId); ct.ThrowIfCancellationRequested();
        var datos = new CrearVehiculoSolicitud { ClienteId = s.ClienteId };
        Normalizar(s, datos); Validar(datos); ValidarAnio(datos);
        return repositorio.CrearAsync(datos, autorId, ct);
    }
    public Task<VehiculoConsulta> EditarAsync(int id, EditarVehiculoSolicitud s, int autorId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Identidad(autorId); IdValido(id); ct.ThrowIfCancellationRequested();
        var datos = new EditarVehiculoSolicitud();
        Normalizar(s, datos); Validar(datos); ValidarAnio(datos);
        return repositorio.EditarAsync(id, datos, autorId, ct);
    }
    public Task InactivarAsync(int id, int autorId, CancellationToken ct = default)
    {
        Identidad(autorId); IdValido(id); ct.ThrowIfCancellationRequested();
        return repositorio.InactivarAsync(id, autorId, ct);
    }
    public Task<VehiculoConsulta> TransferirAsync(int id, TransferirVehiculoSolicitud s, int autorId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Identidad(autorId); IdValido(id); ct.ThrowIfCancellationRequested(); Validar(s);
        return repositorio.TransferirAsync(id, s.ClienteId!.Value, autorId, ct);
    }
    public Task<VehiculoConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default)
    {
        Lectura(usuarioId, rol); IdValido(id); ct.ThrowIfCancellationRequested();
        return repositorio.ObtenerAsync(id, usuarioId, rol, ct);
    }
    public Task<PaginaVehiculos> ListarAsync(ConsultaVehiculosSolicitud s, int usuarioId, string rol, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(s);
        Lectura(usuarioId, rol); ct.ThrowIfCancellationRequested();
        var datos = new ConsultaVehiculosSolicitud
        {
            Buscar = s.Buscar?.Trim(), ClienteId = s.ClienteId, Activo = s.Activo,
            Pagina = s.Pagina, TamanoPagina = s.TamanoPagina
        };
        Validar(datos);
        return repositorio.ListarAsync(datos, usuarioId, rol, ct);
    }
    private static void Normalizar(EditarVehiculoSolicitud s, EditarVehiculoSolicitud d)
    {
        d.Placa = s.Placa?.Trim().ToUpperInvariant() ?? string.Empty;
        d.Marca = s.Marca?.Trim() ?? string.Empty; d.Modelo = s.Modelo?.Trim() ?? string.Empty;
        d.Anio = s.Anio; d.Color = s.Color?.Trim() ?? string.Empty;
        d.Combustible = s.Combustible?.Trim() ?? string.Empty;
        d.Vin = string.IsNullOrWhiteSpace(s.Vin) ? null : s.Vin.Trim();
        d.KilometrajeActual = s.KilometrajeActual;
    }
    private void ValidarAnio(EditarVehiculoSolicitud s)
    {
        int maximo = reloj.GetLocalNow().Year + 1;
        if (s.Anio!.Value > maximo)
            throw new ErrorVehiculos(MotivoErrorVehiculos.DatosInvalidos, $"El año debe estar entre 1950 y {maximo}.");
    }
    private static void Validar(object datos)
    {
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(datos, new ValidationContext(datos), errores, true))
            throw new ErrorVehiculos(MotivoErrorVehiculos.DatosInvalidos, string.Join(" ", errores.Select(x => x.ErrorMessage)));
    }
    private static void Identidad(int id)
    {
        if (id <= 0) throw new ErrorVehiculos(MotivoErrorVehiculos.SinPermiso, "Se requiere una identidad válida.");
    }
    private static void Lectura(int id, string rol)
    {
        Identidad(id);
        if (rol is not ("Administrador" or "Recepcionista" or "Cliente" or "Mecánico"))
            throw new ErrorVehiculos(MotivoErrorVehiculos.SinPermiso, "El rol no está autorizado.");
    }
    private static void IdValido(int id)
    {
        if (id <= 0) throw new ErrorVehiculos(MotivoErrorVehiculos.DatosInvalidos, "El identificador debe ser positivo.");
    }
}
