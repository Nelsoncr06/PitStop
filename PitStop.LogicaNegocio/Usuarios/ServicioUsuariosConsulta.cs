using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Usuarios;

// Delega al repositorio el listado y la consulta individual de usuarios.
namespace PitStop.LogicaNegocio.Usuarios
{
    public sealed class ServicioUsuariosConsulta : IServicioUsuariosConsulta
    {
        private readonly IUsuariosConsultaRepositorio _repositorio;

        public ServicioUsuariosConsulta(IUsuariosConsultaRepositorio repositorio) =>
            _repositorio = repositorio;

        public Task<IReadOnlyList<UsuarioConsulta>> ListarAsync(
            CancellationToken cancellationToken = default) =>
            _repositorio.ListarAsync(cancellationToken);

        public Task<UsuarioConsulta?> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            // Exige un identificador positivo antes de consultar el repositorio.
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

            return _repositorio.ObtenerAsync(id, cancellationToken);
        }
    }
}