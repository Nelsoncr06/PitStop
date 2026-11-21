using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PitStop.Datos.Repositorios;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.DTOs.Usuarios;

// Administra las cuentas de usuario y la configuración del taller.
// se comunica con los repositorios de datos para realizar las operaciones necesarias.
namespace PitStop.LogicaNegocio.Administracion;

// Implementa la lógica de negocio del módulo 1.
public sealed class ServicioAdministracion(
    IAdministracionUsuariosRepositorio usuarios,
    IConfiguracionTallerRepositorio configuracion)
{
    // Quita los espacios al inicio y al final del nombre y el correo antes de validar.
    public Task<UsuarioConsulta> EditarAsync(
        int autorId,
        int id,
        EditarUsuarioSolicitud solicitud,
        CancellationToken ct)
    {
        var datos = new EditarUsuarioSolicitud
        {
            Nombre = solicitud.Nombre?.Trim() ?? string.Empty,
            Correo = solicitud.Correo?.Trim() ?? string.Empty,
            Rol = solicitud.Rol,
            Contrasena = solicitud.Contrasena
        };

        Validar(datos);
        return usuarios.EditarAsync(autorId, id, datos, ct);
    }

    public Task InactivarAsync(int autorId, int id, CancellationToken ct) =>
        usuarios.InactivarAsync(autorId, id, ct);

    public Task<ConfiguracionConsulta> ConsultarAsync(CancellationToken ct) =>
        configuracion.ConsultarAsync(ct);

    public Task<ConfiguracionConsulta> CambiarAsync(
        int autorId,
        CambiarConfiguracionSolicitud solicitud,
        CancellationToken ct)
    {
        Validar(solicitud);

        // Valida también la configuración SMTP cuando se incluye en la solicitud.
        if (solicitud.Smtp is not null)
            Validar(solicitud.Smtp);

        return configuracion.CambiarAsync(autorId, solicitud, ct);
    }

    // Reúne los mensajes de validación en un solo error de administración.
    private static void Validar(object valor)
    {
        var errores = new List<ValidationResult>();

        if (!Validator.TryValidateObject(valor, new ValidationContext(valor), errores, validateAllProperties: true))
            throw new ErrorAdministracion(
                MotivoAdministracion.DatosInvalidos,
                string.Join(" ", errores.Select(e => e.ErrorMessage)));
    }
}