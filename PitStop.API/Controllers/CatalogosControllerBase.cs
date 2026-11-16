using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PitStop.API.Seguridad;
using PitStop.Entidades.DTOs.Catalogos;

namespace PitStop.API.Controllers;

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
        if (!IdentidadToken.TryLeer(User, out int autorId, out _, out _)) return Unauthorized();
        try { return await accion(autorId); }
        catch (ErrorCatalogos error)
        {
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
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "No se pudo procesar el catálogo.");
            return Problem(statusCode: 500, title: "No se pudo procesar el catálogo.");
        }
    }
}
