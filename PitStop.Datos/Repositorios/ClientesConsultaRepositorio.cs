using System;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Clientes;
using PitStop.Entidades.Modelos;

namespace PitStop.Datos.Repositorios;

public sealed class ClientesConsultaRepositorio(PitStopDbContext contexto) : IClientesConsultaRepositorio
{
    private static readonly Expression<Func<Cliente, ClienteConsulta>> Campos = cliente => new ClienteConsulta
    {
        Id = cliente.Id, Identificacion = cliente.Identificacion, Nombre = cliente.Nombre,
        Telefono = cliente.Telefono, Correo = cliente.Correo, Direccion = cliente.Direccion,
        Activo = cliente.Activo, UsuarioId = cliente.UsuarioId
    };

    private IQueryable<Cliente> Visibles(int usuarioId, string rol)
    {
        var consulta = contexto.Clientes.AsNoTracking();
        return rol switch
        {
            "Administrador" or "Recepcionista" => consulta,
            "Cliente" => consulta.Where(c => c.UsuarioId == usuarioId),
            "Mecánico" => consulta.Where(c => contexto.OrdenesTrabajo.Any(o => o.ClienteId == c.Id && o.MecanicoId == usuarioId)),
            _ => consulta.Where(c => false)
        };
    }

    public Task<ClienteConsulta?> ObtenerAsync(int id, int usuarioId, string rol, CancellationToken cancellationToken = default) =>
        Visibles(usuarioId, rol).Where(c => c.Id == id).Select(Campos).SingleOrDefaultAsync(cancellationToken);

    public async Task<PaginaClientes> ListarAsync(ConsultaClientesSolicitud consulta, int usuarioId, string rol,
        CancellationToken cancellationToken = default)
    {
        // Mantiene el conteo y la página en una misma vista de los datos durante esta consulta corta.
        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var clientes = Visibles(usuarioId, rol);
        if (consulta.Activo is bool activo)
            clientes = clientes.Where(c => c.Activo == activo);
        if (!string.IsNullOrEmpty(consulta.Buscar))
        {
            string buscar = consulta.Buscar;
            clientes = clientes.Where(c => c.Nombre.Contains(buscar) || c.Identificacion.Contains(buscar)
                || contexto.Vehiculos.Any(v => v.ClienteId == c.Id && v.Placa.Contains(buscar)
                    && (rol != "Mecánico" || contexto.OrdenesTrabajo.Any(o => o.VehiculoId == v.Id
                        && o.ClienteId == c.Id && o.MecanicoId == usuarioId))));
        }

        int total = await clientes.CountAsync(cancellationToken);
        long desplazamiento = ((long)consulta.Pagina - 1) * consulta.TamanoPagina;
        ClienteConsulta[] elementos = Array.Empty<ClienteConsulta>();
        if (desplazamiento < total)
            elementos = await clientes.OrderBy(c => c.Id).Skip((int)desplazamiento)
                .Take(consulta.TamanoPagina).Select(Campos).ToArrayAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return new PaginaClientes
        {
            Elementos = elementos, Pagina = consulta.Pagina, TamanoPagina = consulta.TamanoPagina,
            TotalRegistros = total, TotalPaginas = (int)((total + (long)consulta.TamanoPagina - 1) / consulta.TamanoPagina)
        };
    }
}
