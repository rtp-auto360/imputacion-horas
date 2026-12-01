using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Imputaciones;

/// <summary>Imputaciones del usuario efectivo (respeta la impersonación).</summary>
[ApiController]
[Route("api/imputaciones")]
[Authorize]
public sealed class ImputacionesController(ImputacionesService service) : ControllerBase
{
    /// <summary>Vista semanal o mensual: ?desde=&amp;hasta= (máx. 62 días).</summary>
    [HttpGet("resumen")]
    public Task<ResumenPeriodoDto> Resumen([FromQuery] DateOnly desde, [FromQuery] DateOnly hasta, CancellationToken ct) =>
        service.ResumenAsync(desde, hasta, ct);

    [HttpGet("contexto")]
    public Task<ContextoDto> Contexto([FromQuery] int proyectoId, [FromQuery] DateOnly fecha, CancellationToken ct) =>
        service.ContextoAsync(proyectoId, fecha, ct);

    /// <summary>Resumen anual: ?anio=2026&amp;agrupacion=mes|semana.</summary>
    [HttpGet("anual")]
    public Task<ResumenAnualDto> Anual([FromQuery] int anio, [FromQuery] string? agrupacion, CancellationToken ct) =>
        service.AnualAsync(anio, agrupacion ?? "mes", ct);

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] CrearImputacionRequest request, CancellationToken ct)
    {
        var id = await service.CrearAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, new { id });
    }

    /// <summary>Fija las horas por día de un proyecto (modal Modificar).</summary>
    [HttpPut("proyecto/{proyectoId:int}")]
    public async Task<IActionResult> GuardarDias(int proyectoId, [FromBody] GuardarDiasRequest request, CancellationToken ct)
    {
        await service.GuardarDiasAsync(proyectoId, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        await service.EliminarAsync(id, ct);
        return NoContent();
    }

    /// <summary>Borra las imputaciones de un proyecto en un rango (eliminación semanal).</summary>
    [HttpDelete("proyecto/{proyectoId:int}")]
    public async Task<IActionResult> EliminarRango(int proyectoId, [FromQuery] DateOnly desde, [FromQuery] DateOnly hasta, CancellationToken ct)
    {
        var borradas = await service.EliminarRangoAsync(proyectoId, desde, hasta, ct);
        return Ok(new { borradas });
    }
}
