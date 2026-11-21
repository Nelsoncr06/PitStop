using System;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Vehiculos;
using PitStop.Entidades.Modelos;

// Gestiona las fichas de vehículos y sus permisos de consulta.
namespace PitStop.Datos.Repositorios;

public sealed class VehiculosRepositorio(PitStopDbContext db, TimeProvider reloj) : IVehiculosRepositorio
{
    private static readonly Expression<Func<Vehiculo, VehiculoConsulta>> Campos = v => new VehiculoConsulta
    {
        Id = v.Id,
        Placa = v.Placa,
        Marca = v.Marca,
        Modelo = v.Modelo,
        Anio = v.Anio,
        Color = v.Color,
        Combustible = v.Combustible,
        Vin = v.Vin,
        KilometrajeActual = v.KilometrajeActual,
        ClienteId = v.ClienteId,
        Activo = v.Activo
    };

    // Valida el propietario y la placa antes de registrar el vehículo.
    public Task<VehiculoConsulta> CrearAsync(CrearVehiculoSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            await PropietarioActivoAsync(s.ClienteId!.Value, ct);
            await PlacaDisponibleAsync(s.Placa, 0, ct);
            var v = new Vehiculo { ClienteId = s.ClienteId.Value, Activo = true };
            Aplicar(v, s);
            db.Vehiculos.Add(v);
            // Obtiene el Id dentro de la transacción; un fallo posterior revierte también este INSERT.
            await db.SaveChangesAsync(ct);
            Registrar(v.Id, autorId, "Crear vehículo", $"Vehículo registrado para el cliente {v.ClienteId}.");
            return Ficha(v);
        }, ct);

    // Comprueba la disponibilidad de la placa y evita reducir el kilometraje.
    public Task<VehiculoConsulta> EditarAsync(int id, EditarVehiculoSolicitud s, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            var v = await CargarAsync(id, ct);
            if (s.KilometrajeActual!.Value < v.KilometrajeActual)
                throw new ErrorVehiculos(MotivoErrorVehiculos.Conflicto, "El kilometraje no puede disminuir.");
            await PlacaDisponibleAsync(s.Placa, id, ct);
            bool cambio = (v.Placa, v.Marca, v.Modelo, v.Anio, v.Color, v.Combustible, v.Vin, v.KilometrajeActual)
                != (s.Placa, s.Marca, s.Modelo, s.Anio!.Value, s.Color, s.Combustible, s.Vin, s.KilometrajeActual.Value);
            if (cambio)
            {
                Aplicar(v, s);
                Registrar(id, autorId, "Editar vehículo", "Ficha del vehículo actualizada.");
            }
            return Ficha(v);
        }, ct);

    // Marca el vehículo como inactivo y conserva su historial.
    public async Task InactivarAsync(int id, int autorId, CancellationToken ct = default)
    {
        await EscribirAsync(autorId, async () =>
        {
            var v = await CargarAsync(id, ct);
            if (v.Activo)
            {
                v.Activo = false;
                Registrar(id, autorId, "Inactivar vehículo", "Vehículo inactivado; historial conservado.");
            }
            return v.Id;
        }, ct);
    }

    // Cambia el propietario y registra el traspaso en la bitácora.
    public Task<VehiculoConsulta> TransferirAsync(int id, int clienteId, int autorId, CancellationToken ct = default) =>
        EscribirAsync(autorId, async () =>
        {
            var v = await CargarAsync(id, ct);
            // Repetir una transferencia ya confirmada no cambia ni duplica la bitácora.
            if (v.ClienteId == clienteId) return Ficha(v);
            await PropietarioActivoAsync(clienteId, ct);
            int anterior = v.ClienteId;
            v.ClienteId = clienteId;
            Registrar(id, autorId, "Transferir vehículo", $"Cliente anterior: {anterior}. Cliente actual: {clienteId}.");
            // Nunca se actualizan ClienteId de órdenes o facturas históricas.
            return Ficha(v);
        }, ct);

    // Verifica los permisos del autor y guarda el cambio en una transacción.
    private async Task<T> EscribirAsync<T>(int autorId, Func<Task<T>> cambiar, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Mismo orden que clientes: coordina altas/transferencias con inactivación del propietario.
            await EscrituraAdministrativa.BloquearAsync(db, "PitStop.M2.Clientes", ct);
            await EscrituraAdministrativa.BloquearAsync(db, "PitStop.M2.Vehiculos", ct);
            await AccesoCuentaRepositorio.BloquearCuentaAsync(db, autorId, ct);
            var roles = await (from u in db.Users
                               join ur in db.UserRoles on u.Id equals ur.UserId
                               join r in db.Roles on ur.RoleId equals r.Id
                               where u.Id == autorId && u.Activo
                               select r.Name).ToArrayAsync(ct);
            if (autorId <= 0 || roles.Length != 1 || roles[0] is not ("Administrador" or "Recepcionista"))
                throw new ErrorVehiculos(MotivoErrorVehiculos.SinPermiso, "Se requiere un administrador o recepcionista activo.");
            T resultado = await cambiar();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception error)
        {
            db.ChangeTracker.Clear();
            if (error is DbUpdateException duplicado && EscrituraAdministrativa.EsDuplicado(duplicado))
                throw new ErrorVehiculos(MotivoErrorVehiculos.Conflicto, "La placa ya está registrada.");
            if (error.GetBaseException() is SqlException sql && sql.Number is 1205 or 1222 or 51021)
                throw new ErrorVehiculos(MotivoErrorVehiculos.Conflicto, "Otra operación está en curso. Consulta antes de reintentar.");
            throw;
        }
    }

    // Carga el vehículo por su identificador y actualiza sus datos desde la base.
    private async Task<Vehiculo> CargarAsync(int id, CancellationToken ct)
    {
        var v = await db.Vehiculos.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ErrorVehiculos(MotivoErrorVehiculos.NoEncontrado, "No se encontró el vehículo.");
        await db.Entry(v).ReloadAsync(ct);
        return v;
    }
    // Comprueba que el cliente exista y esté activo.
    private async Task PropietarioActivoAsync(int id, CancellationToken ct)
    {
        if (!await db.Clientes.AnyAsync(c => c.Id == id && c.Activo, ct))
            throw new ErrorVehiculos(MotivoErrorVehiculos.DatosInvalidos, "Selecciona un cliente existente y activo.");
    }
    // Verifica si la placa está registrada en otro vehículo.
    private async Task PlacaDisponibleAsync(string placa, int id, CancellationToken ct)
    {
        if (await db.Vehiculos.AnyAsync(v => v.Id != id && v.Placa == placa, ct))
            throw new ErrorVehiculos(MotivoErrorVehiculos.Conflicto, "La placa ya está registrada.");
    }
    private void Registrar(int id, int autorId, string accion, string detalle) => db.Bitacoras.Add(new Bitacora
    {
        UsuarioId = autorId,
        Entidad = "Vehiculo",
        EntidadId = id,
        Accion = accion,
        Detalle = detalle,
        Fecha = reloj.GetUtcNow().UtcDateTime
    });
    private static void Aplicar(Vehiculo v, EditarVehiculoSolicitud s)
    {
        v.Placa = s.Placa; v.Marca = s.Marca; v.Modelo = s.Modelo; v.Anio = s.Anio!.Value;
        v.Color = s.Color; v.Combustible = s.Combustible; v.Vin = s.Vin;
        v.KilometrajeActual = s.KilometrajeActual!.Value;
    }
    private static VehiculoConsulta Ficha(Vehiculo v) => new()
    {
        Id = v.Id,
        Placa = v.Placa,
        Marca = v.Marca,
        Modelo = v.Modelo,
        Anio = v.Anio,
        Color = v.Color,
        Combustible = v.Combustible,
        Vin = v.Vin,
        KilometrajeActual = v.KilometrajeActual,
        ClienteId = v.ClienteId,
        Activo = v.Activo
    };

    // Aplica las reglas de visibilidad de vehículos de acuerdo con el rol.
    private IQueryable<Vehiculo> Visibles(int usuarioId, string rol)
    {
        var q = db.Vehiculos.AsNoTracking();
        return rol switch
        {
            "Administrador" or "Recepcionista" => q,
            "Cliente" => q.Where(v => db.Clientes.Any(c =>
                c.Id == v.ClienteId &&
                c.Activo &&
                c.UsuarioId == usuarioId)),
            // No revela la ficha del nuevo dueño a un mecánico vinculado solo a un servicio del anterior.
            "Mecánico" => q.Where(v => db.OrdenesTrabajo.Any(o => o.VehiculoId == v.Id
                && o.ClienteId == v.ClienteId && o.MecanicoId == usuarioId)),
            _ => q.Where(v => false)
        };
    }
    // Busca un vehículo por su identificador entre las fichas visibles para el usuario.
    public Task<VehiculoConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken ct = default) =>
        Visibles(usuarioId, rol).Where(v => v.Id == id).Select(Campos).SingleOrDefaultAsync(ct);

    // Filtra por estado, cliente o búsqueda y devuelve una página de resultados.
    public async Task<PaginaVehiculos> ListarAsync(ConsultaVehiculosSolicitud s, int usuarioId, string rol, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var q = Visibles(usuarioId, rol);
        if (s.Activo is bool activo) q = q.Where(v => v.Activo == activo);
        if (s.ClienteId is int clienteId) q = q.Where(v => v.ClienteId == clienteId);
        if (!string.IsNullOrEmpty(s.Buscar))
        {
            string buscar = s.Buscar;
            q = q.Where(v => v.Placa.Contains(buscar) || db.Clientes.Any(c => c.Id == v.ClienteId
                && (c.Nombre.Contains(buscar) || c.Identificacion.Contains(buscar))));
        }
        // La paginación se calcula sobre el total de registros visibles, no sobre la página actual.
        int total = await q.CountAsync(ct);
        long salto = ((long)s.Pagina - 1) * s.TamanoPagina;
        VehiculoConsulta[] elementos = Array.Empty<VehiculoConsulta>();
        if (salto < total) elementos = await q.OrderBy(v => v.Id).Skip((int)salto).Take(s.TamanoPagina).Select(Campos).ToArrayAsync(ct);
        await tx.CommitAsync(ct);
        return new PaginaVehiculos
        {
            Elementos = elementos,
            Pagina = s.Pagina,
            TamanoPagina = s.TamanoPagina,
            TotalRegistros = total,
            TotalPaginas = (int)((total + (long)s.TamanoPagina - 1) / s.TamanoPagina)
        };
    }
}
