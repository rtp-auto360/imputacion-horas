using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Proyectos;

/// <summary>Proyectos del usuario efectivo (respeta la impersonación).</summary>
[ApiController]
[Route("api/proyectos")]
[Authorize]
public sealed class ProyectosController(ProyectosService service) : ControllerBase
{
    private static readonly TableColumn<MiProyectoRow>[] Columns =
    [
        new("codigo", "Código", p => p.Codigo),
        new("nombre", "Nombre", p => p.Nombre),
        new("cliente", "Cliente", p => p.Cliente),
        new("fase", "Fase", p => p.Fase),
        new("descripcion", "Descripción", p => p.Descripcion),
        new("tipo", "Tipo", p => p.Tipo),
        new("fechaDesde", "Válido desde", p => p.FechaDesde),
        new("fechaHasta", "Válido hasta", p => p.FechaHasta),
        new("horas", "Horas", p => p.Horas),
        new("presupuesto", "Presupuesto (h)", p => p.Presupuesto),
        new("saldo", "Saldo (h)", p => p.Saldo),
    ];

    /// <summary>Tabla "Mis proyectos".</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        TableEngine.Respond(Request, await service.MisProyectosAsync(ct), Columns, "Mis proyectos");

    /// <summary>Proyectos para el selector al imputar; con ?fecha= solo los válidos ese día.</summary>
    [HttpGet("imputables")]
    public Task<List<ProyectoImputable>> Imputables([FromQuery] DateOnly? fecha, CancellationToken ct) =>
        service.ImputablesAsync(fecha, ct);

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] ProyectoRequest request, CancellationToken ct)
    {
        var p = await service.CrearPersonalAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, new { p.Id });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modificar(int id, [FromBody] ProyectoRequest request, CancellationToken ct)
    {
        await service.ModificarPersonalPropioAsync(id, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        await service.EliminarPersonalPropioAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Gestión de proyectos (admin): pestañas Generales y Personales.</summary>
[ApiController]
[Route("api/admin/proyectos")]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminProyectosController(ProyectosService service) : ControllerBase
{
    private static readonly TableColumn<ProyectoAdminRow>[] GeneralesColumns =
    [
        new("codigo", "Código", p => p.Codigo),
        new("nombre", "Nombre", p => p.Nombre),
        new("cliente", "Cliente", p => p.Cliente),
        new("fase", "Fase", p => p.Fase),
        new("descripcion", "Descripción", p => p.Descripcion),
        new("fechaDesde", "Válido desde", p => p.FechaDesde),
        new("fechaHasta", "Válido hasta", p => p.FechaHasta),
        new("tipoPresupuesto", "Tipo", p => p.TipoPresupuesto),
        new("presupuesto", "Presupuesto (h)", p => p.Presupuesto),
        new("usuarios", "Usuarios asignados", p => p.Usuarios),
        new("horas", "Horas", p => p.Horas),
        new("saldo", "Saldo (h)", p => p.Saldo),
    ];

    private static readonly TableColumn<ProyectoAdminRow>[] PersonalesColumns =
    [
        new("propietarioNombre", "Usuario", p => p.PropietarioNombre ?? p.PropietarioEmail),
        new("propietarioEmail", "Email", p => p.PropietarioEmail),
        new("codigo", "Código", p => p.Codigo),
        new("nombre", "Nombre", p => p.Nombre),
        new("cliente", "Cliente", p => p.Cliente),
        new("fase", "Fase", p => p.Fase),
        new("descripcion", "Descripción", p => p.Descripcion),
        new("horas", "Horas", p => p.Horas),
        new("creadoEn", "Creado", p => p.CreadoEn),
    ];

    [HttpGet("generales")]
    public async Task<IActionResult> Generales(CancellationToken ct) =>
        TableEngine.Respond(Request, await service.AdminListAsync(TipoProyecto.General, null, ct), GeneralesColumns, "Proyectos generales");

    /// <summary>Proyectos personales de todos los usuarios; ?usuario=email para uno concreto.</summary>
    [HttpGet("personales")]
    public async Task<IActionResult> Personales([FromQuery] string? usuario, CancellationToken ct) =>
        TableEngine.Respond(Request, await service.AdminListAsync(TipoProyecto.Personal, usuario, ct), PersonalesColumns, "Proyectos personales");

    [HttpPost("generales")]
    public async Task<IActionResult> CrearGeneral([FromBody] ProyectoRequest request, CancellationToken ct)
    {
        var p = await service.CrearGeneralAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, new { p.Id });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modificar(int id, [FromBody] ProyectoRequest request, CancellationToken ct)
    {
        await service.ModificarAdminAsync(id, request, ct);
        return NoContent();
    }

    /// <summary>Lo que se perdería al borrar: para el diálogo de confirmación.</summary>
    [HttpGet("{id:int}/impacto")]
    public Task<ImpactoBorrado> Impacto(int id, CancellationToken ct) => service.ImpactoAsync(id, ct);

    [HttpDelete("{id:int}")]
    public Task<ImpactoBorrado> Eliminar(int id, [FromQuery] bool confirmar, CancellationToken ct) =>
        service.EliminarAdminAsync(id, confirmar, ct);
}
