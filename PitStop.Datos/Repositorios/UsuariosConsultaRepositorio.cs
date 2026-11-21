using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Usuarios;

namespace PitStop.Datos.Repositorios
// clase de repositorio para la consulta de usuarios, implementa IUsuariosConsultaRepositorio
//realiza operaciones de consulta de usuarios en la base de datos utilizando Entity Framework Core
{
    public sealed class UsuariosConsultaRepositorio : IUsuariosConsultaRepositorio
    {
        private readonly PitStopDbContext _contexto;
        public UsuariosConsultaRepositorio(PitStopDbContext contexto) => _contexto = contexto;

        // Devuelve las cuentas ordenadas por identificador.
        public async Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(
            CancellationToken cancellationToken = default)
        {
            var filas = await Consulta().OrderBy(u => u.Id).ToListAsync(cancellationToken);
            return filas.Select(Convertir).ToArray();
        }

        // Busca una cuenta por su identificador.
        public async Task<UsuarioConsulta?> ObtenerAsync(int id,
            CancellationToken cancellationToken = default)
        {
            var fila = await Consulta().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
            return fila is null ? null : Convertir(fila);
        }
        // Proyecta los datos de la cuenta y los roles asignados.
        private IQueryable<UsuarioConRoles> Consulta() =>
            _contexto.Users.AsNoTracking().Select(u => new UsuarioConRoles
            {
                Id = u.Id,
                Nombre = u.Nombre,
                Correo = u.Email,
                Activo = u.Activo,
                Roles = (from vinculo in _contexto.UserRoles
                         join rol in _contexto.Roles on vinculo.RoleId equals rol.Id
                         where vinculo.UserId == u.Id
                         select rol.Name).ToList()
            });

        private static UsuarioConsulta Convertir(UsuarioConRoles fila)
        {
            // El modelo de PitStop define un rol por usuario. No ocultar una
            // inconsistencia escogiendo arbitrariamente el primero de varios.
            if (fila.Roles.Count != 1 || fila.Roles[0] is not
                ("Administrador" or "Recepcionista" or "Mecánico" or "Cliente"))
                throw new InvalidOperationException(
                    "Existe una cuenta sin un unico rol valido de PitStop.");

            return new UsuarioConsulta
            {
                Id = fila.Id, Nombre = fila.Nombre, Correo = fila.Correo ?? string.Empty,
                Rol = fila.Roles[0]!, Activo = fila.Activo
            };
        }

        // Proyeccion de consulta; no es una entidad ni agrega tablas o campos.
        private sealed class UsuarioConRoles
        {
            public int Id { get; set; }
            public string Nombre { get; set; } = string.Empty;
            public string? Correo { get; set; }
            public bool Activo { get; set; }
            public List<string?> Roles { get; set; } = new();
        }
    }
}
