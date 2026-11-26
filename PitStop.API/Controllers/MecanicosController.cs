using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Usuarios;

//Esta clase es un controlador de API para manejar las operaciones relacionadas con los mecánicos en el sistema PitStop.
//Proporciona un endpoint para listar los mecánicos disponibles, asegurando que solo los usuarios con los roles de
//"Administrador" o "Recepcionista" puedan acceder a esta información. Además, implementa filtros de error y configuraciones
//de caché para mejorar la seguridad y el rendimiento de la API.
namespace PitStop.API.Controllers;

[ApiController, Route("api/mecanicos")]
[Authorize(Roles = "Administrador,Recepcionista")]
[TypeFilter(typeof(ErroresAdministracion))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(401), ProducesResponseType(403)]
[ProducesResponseType(typeof(ProblemDetails), 500)]
public sealed class MecanicosController(ServicioMecanicosConsulta servicio) : ControllerBase
{
    [HttpGet, ProducesResponseType(typeof(MecanicoSeleccion[]), 200)]
    public Task<MecanicoSeleccion[]> Listar(CancellationToken ct) => servicio.ListarAsync(ct);
}
