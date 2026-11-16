using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PitStop.API.Administracion;
using PitStop.Entidades.DTOs.Usuarios;
using PitStop.LogicaNegocio.Usuarios;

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
