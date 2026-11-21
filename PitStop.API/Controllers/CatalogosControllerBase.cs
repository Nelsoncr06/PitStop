using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Catalogos;

// Esta clase base proporciona un método común para ejecutar acciones de catálogo con manejo de errores y autorización.
namespace PitStop.API.Controllers;

// realiza la ejecución de una acción de catálogo, manejando errores específicos y devolviendo respuestas HTTP apropiadas.
[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 404)]
[ProducesResponseType(typeof(ProblemDetails), 409)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public abstract class CatalogosControllerBase(ILogger logger) : ControllerBase
{
    protected async Task<IActionResult> Ejecutar(Func<int, Task<IActionResult>> accion, CancellationToken ct)
    {
        // Obtiene el ID del usuario desde el token antes de ejecutar la acción.
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        try { return await accion(autorId); }
        catch (ErrorCatalogos error)
        {
            // Convierte los errores del catálogo en respuestas HTTP.
            if (error.Motivo == MotivoErrorCatalogos.SinPermiso) return Forbid();
            int codigo = error.Motivo switch
            {
                MotivoErrorCatalogos.DatosInvalidos => 400,
                MotivoErrorCatalogos.NoEncontrado => 404,
                MotivoErrorCatalogos.Conflicto => 409,
                _ => 500
            };
            return Problem(statusCode: codigo, title: codigo == 500 ? "No se pudo procesar el catálogo." : error.Message);
        }
        // Propaga la cancelación de la solicitud.
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            // Registra el error inesperado y devuelve un mensaje genérico al cliente.
            logger.LogError(error, "No se pudo procesar el catálogo.");
            return Problem(statusCode: 500, title: "No se pudo procesar el catálogo.");
        }
    }
}