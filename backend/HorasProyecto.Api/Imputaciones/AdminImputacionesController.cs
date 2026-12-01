using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Proyectos;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Imputaciones;

public sealed record ImputacionAdminRow(
    int Id, DateOnly Fecha, string UsuarioEmail, string? UsuarioNombre, int ProyectoId, string? Codigo, string Proyecto,
    string? Cliente, string? Fase, string Tipo, double HorasImputadas, double HorasRectificadas, bool Rectificada, string? RectificadoPor, DateTime? RectificadoEn);

public sealed record RectificarRequest(double Horas);

public sealed record InformeRow(
    int? ProyectoId, string? Codigo, string? Proyecto, string? Cliente, string? Fase, string? Tipo, string? UsuarioEmail, string? UsuarioNombre,
    int Dias, int? Proyectos, int? Usuarios, double HorasImputadas, double Horas);

/// <summary>Imputaciones de todos los usuarios: consulta, rectificación e informes (solo admin).</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminImputacionesController(HorasDbContext db, CurrentUser user, AuditService audit) : ControllerBase
{
    private static readonly TableColumn<ImputacionAdminRow>[] Columns =
    [
        new("fecha", "Fecha", r => r.Fecha),
        new("usuarioNombre", "Usuario", r => r.UsuarioNombre ?? r.UsuarioEmail),
        new("codigo", "Código", r => r.Codigo),
        new("proyecto", "Proyecto", r => r.Proyecto),
        new("cliente", "Cliente", r => r.Cliente),
        new("fase", "Fase", r => r.Fase),
        new("tipo", "Tipo", r => r.Tipo),
        new("horasImputadas", "Horas imputadas", r => r.HorasImputadas),
        new("horasRectificadas", "Horas rectificadas", r => r.HorasRectificadas),
        new("rectificadoPor", "Rectificado por", r => r.RectificadoPor),
        new("rectificadoEn", "Rectificado el", r => r.RectificadoEn),
    ];

    /// <summary>Tabla de imputaciones de todos los usuarios. Filtros opcionales: desde, hasta, usuario, proyectoId.</summary>
    [HttpGet("imputaciones")]
    public async Task<IActionResult> List(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] string? usuario, [FromQuery] int? proyectoId,
        CancellationToken ct)
    {
        var rows = await Filtrar(desde, hasta, usuario, proyectoId)
            .Select(i => new ImputacionAdminRow(i.Id, i.Fecha, i.UsuarioEmail, i.UsuarioNombre, i.ProyectoId, i.Proyecto.Codigo,
                i.Proyecto.Nombre, i.Proyecto.Cliente, i.Proyecto.Fase, i.Proyecto.Tipo == TipoProyecto.General ? ProyectosService.TextoGeneral : ProyectosService.TextoPersonal,
                i.HorasImputadas, i.HorasRectificadas, i.RectificadoEn != null, i.RectificadoPor, i.RectificadoEn))
            .ToListAsync(ct);
        return TableEngine.Respond(Request, rows, Columns, "Imputaciones");
    }

    /// <summary>Rectifica las horas vigentes. Conserva las imputadas y bloquea la imputación para el consultor.</summary>
    [HttpPut("imputaciones/{id:int}/rectificacion")]
    public async Task<IActionResult> Rectificar(int id, [FromBody] RectificarRequest request, CancellationToken ct)
    {
        if (request.Horas < 0 || request.Horas > 24 || !Calendario.EsMultiploDeMedia(request.Horas))
        {
            throw ApiException.BadRequest("Las horas rectificadas deben estar entre 0 y 24, en fracciones de 0,5.");
        }

        var imp = await db.Imputaciones.FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw ApiException.NotFound("La imputación no existe.");
        var antes = ImputacionesService.Snapshot(imp);
        imp.HorasRectificadas = request.Horas;
        imp.RectificadoPor = user.RealEmail;
        imp.RectificadoEn = DateTime.UtcNow;
        audit.Add("imputacion", imp.Id, "rectificar", antes, ImputacionesService.Snapshot(imp));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Deshace la rectificación: vuelve a las horas imputadas y desbloquea.</summary>
    [HttpDelete("imputaciones/{id:int}/rectificacion")]
    public async Task<IActionResult> DeshacerRectificacion(int id, CancellationToken ct)
    {
        var imp = await db.Imputaciones.FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw ApiException.NotFound("La imputación no existe.");
        var antes = ImputacionesService.Snapshot(imp);
        imp.HorasRectificadas = imp.HorasImputadas;
        imp.RectificadoPor = null;
        imp.RectificadoEn = null;
        audit.Add("imputacion", imp.Id, "deshacer-rectificacion", antes, ImputacionesService.Snapshot(imp));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Informe de horas: ?agrupar=proyecto (total por proyecto), usuario (total por persona)
    /// o detalle (proyecto × usuario). Filtros opcionales: desde, hasta, usuario, proyectoId.
    /// </summary>
    [HttpGet("informes/horas")]
    public async Task<IActionResult> Informe(
        [FromQuery] string? agrupar, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta,
        [FromQuery] string? usuario, [FromQuery] int? proyectoId, CancellationToken ct)
    {
        var datos = await Filtrar(desde, hasta, usuario, proyectoId)
            .Select(i => new { i.ProyectoId, i.Proyecto.Codigo, i.Proyecto.Nombre, i.Proyecto.Cliente, i.Proyecto.Fase, i.Proyecto.Tipo, i.UsuarioEmail, i.UsuarioNombre, i.HorasImputadas, i.HorasRectificadas })
            .ToListAsync(ct);

        var modo = (agrupar ?? "detalle").ToLowerInvariant();
        List<InformeRow> rows = modo switch
        {
            "proyecto" => datos.GroupBy(d => new { d.ProyectoId, d.Codigo, d.Nombre, d.Cliente, d.Fase, d.Tipo })
                .Select(g => new InformeRow(g.Key.ProyectoId, g.Key.Codigo, g.Key.Nombre, g.Key.Cliente, g.Key.Fase, ProyectosService.Texto(g.Key.Tipo), null, null,
                    g.Count(), null, g.Select(x => x.UsuarioEmail).Distinct().Count(), g.Sum(x => x.HorasImputadas), g.Sum(x => x.HorasRectificadas)))
                .ToList(),
            "usuario" => datos.GroupBy(d => d.UsuarioEmail)
                .Select(g => new InformeRow(null, null, null, null, null, null, g.Key, g.First().UsuarioNombre,
                    g.Count(), g.Select(x => x.ProyectoId).Distinct().Count(), null, g.Sum(x => x.HorasImputadas), g.Sum(x => x.HorasRectificadas)))
                .ToList(),
            "detalle" => datos.GroupBy(d => new { d.ProyectoId, d.Codigo, d.Nombre, d.Cliente, d.Fase, d.Tipo, d.UsuarioEmail })
                .Select(g => new InformeRow(g.Key.ProyectoId, g.Key.Codigo, g.Key.Nombre, g.Key.Cliente, g.Key.Fase, ProyectosService.Texto(g.Key.Tipo), g.Key.UsuarioEmail,
                    g.First().UsuarioNombre, g.Count(), null, null, g.Sum(x => x.HorasImputadas), g.Sum(x => x.HorasRectificadas)))
                .ToList(),
            _ => throw ApiException.BadRequest("agrupar debe ser proyecto, usuario o detalle."),
        };

        TableColumn<InformeRow>[] columns = modo switch
        {
            "proyecto" => [Codigo, Proyecto, Cliente, Fase, Tipo, new("usuarios", "Usuarios", r => r.Usuarios), Dias, Imputadas, Horas],
            "usuario" => [UsuarioCol, Email, new("proyectos", "Proyectos", r => r.Proyectos), Dias, Imputadas, Horas],
            _ => [Codigo, Proyecto, Cliente, Fase, Tipo, UsuarioCol, Email, Dias, Imputadas, Horas],
        };
        var nombre = modo switch { "proyecto" => "Horas por proyecto", "usuario" => "Horas por persona", _ => "Horas proyecto-persona" };
        return TableEngine.Respond(Request, rows, columns, nombre);
    }

    private static readonly TableColumn<InformeRow> Codigo = new("codigo", "Código", r => r.Codigo);
    private static readonly TableColumn<InformeRow> Proyecto = new("proyecto", "Proyecto", r => r.Proyecto);
    private static readonly TableColumn<InformeRow> Cliente = new("cliente", "Cliente", r => r.Cliente);
    private static readonly TableColumn<InformeRow> Fase = new("fase", "Fase", r => r.Fase);
    private static readonly TableColumn<InformeRow> Tipo = new("tipo", "Tipo", r => r.Tipo);
    private static readonly TableColumn<InformeRow> UsuarioCol = new("usuarioNombre", "Usuario", r => r.UsuarioNombre ?? r.UsuarioEmail);
    private static readonly TableColumn<InformeRow> Email = new("usuarioEmail", "Email", r => r.UsuarioEmail);
    private static readonly TableColumn<InformeRow> Dias = new("dias", "Días", r => r.Dias);
    private static readonly TableColumn<InformeRow> Imputadas = new("horasImputadas", "Horas imputadas", r => r.HorasImputadas);
    private static readonly TableColumn<InformeRow> Horas = new("horas", "Horas (rectificadas)", r => r.Horas);

    private IQueryable<Imputacion> Filtrar(DateOnly? desde, DateOnly? hasta, string? usuario, int? proyectoId)
    {
        var q = db.Imputaciones.AsNoTracking();
        if (desde is { } d) q = q.Where(i => i.Fecha >= d);
        if (hasta is { } h) q = q.Where(i => i.Fecha <= h);
        if (!string.IsNullOrWhiteSpace(usuario))
        {
            var email = usuario.Trim().ToLowerInvariant();
            q = q.Where(i => i.UsuarioEmail == email);
        }
        if (proyectoId is { } p) q = q.Where(i => i.ProyectoId == p);
        return q;
    }
}
