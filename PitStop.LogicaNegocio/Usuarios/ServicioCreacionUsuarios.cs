using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Usuarios;

// Prepara y valida los datos antes de solicitar la creación de una cuenta.
namespace PitStop.LogicaNegocio.Usuarios
{
    public sealed class ServicioCreacionUsuarios : IServicioCreacionUsuarios
    {
        private readonly IUsuariosCreacionRepositorio _repositorio;

        public ServicioCreacionUsuarios(IUsuariosCreacionRepositorio repositorio) =>
            _repositorio = repositorio;

        // se encarga de validar los datos de entrada y de recortar los
        // espacios en blanco del nombre y del correo electrónico.
        // Si la validación falla, devuelve un resultado con los mensajes de error.
        // Si la validación es exitosa, llama al repositorio para crear el usuario.
        public Task<ResultadoCreacionUsuario> CrearAsync(
            CrearUsuarioSolicitud solicitud,
            int administradorId,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(solicitud);
            cancellationToken.ThrowIfCancellationRequested();

            if (administradorId <= 0)
                return Task.FromResult(ResultadoCreacionUsuario.NoAutorizado());

            // Recorta el nombre y el correo, y conserva la contraseña tal como se recibió.
            var entrada = new CrearUsuarioSolicitud
            {
                Nombre = solicitud.Nombre?.Trim() ?? string.Empty,
                Correo = solicitud.Correo?.Trim() ?? string.Empty,
                Rol = solicitud.Rol ?? string.Empty,
                Contrasena = solicitud.Contrasena ?? string.Empty
            };

            // Si la validación falla, devuelve cada mensaje de error una sola vez.
            var errores = new List<ValidationResult>();
            if (!Validator.TryValidateObject(entrada, new ValidationContext(entrada), errores, true))
                return Task.FromResult(ResultadoCreacionUsuario.Invalido(errores
                    .Select(e => e.ErrorMessage ?? "Datos inválidos.")
                    .Distinct()
                    .ToArray()));

            return _repositorio.CrearAsync(entrada, administradorId, cancellationToken);
        }
    }
}