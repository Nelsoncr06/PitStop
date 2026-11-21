using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using PitStop.Entidades.DTOs.Administracion;

namespace PitStop.API.Administracion;

// Filtro acotado a las operaciones administrativas nuevas.
// Se encarga de convertir los errores de administración en respuestas HTTP con el código y mensaje apropiados.
// Se aplica a los controladores de administración mediante [ServiceFilter(typeof(ErroresAdministracion))].
public sealed class ErroresAdministracion(ILogger<ErroresAdministracion> logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is OperationCanceledException && context.HttpContext.RequestAborted.IsCancellationRequested)
            return;
        int codigo = 500;
        string titulo = "No se pudo completar la operación administrativa.";
        if (context.Exception is ErrorAdministracion e)
        {
            codigo = e.Motivo switch
            {
                MotivoAdministracion.DatosInvalidos => 400, MotivoAdministracion.NoEncontrado => 404,
                MotivoAdministracion.Conflicto => 409, MotivoAdministracion.SinPermiso => 403, _ => 500
            };
            if (codigo != 500) titulo = e.Message;
        }
        if (codigo == 500)
            logger.LogError(context.Exception, "Fallo en la operación administrativa.");
        context.Result = new ObjectResult(new ProblemDetails { Status = codigo, Title = titulo })
        {
            StatusCode = codigo, ContentTypes = { "application/problem+json" }
        };
        context.ExceptionHandled = true;
    }
}
