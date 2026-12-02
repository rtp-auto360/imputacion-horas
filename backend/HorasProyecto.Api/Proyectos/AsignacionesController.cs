using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Intranet;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Proyectos;

public sealed record AsignacionRow(
    int ProyectoId, string? Codigo, string Proyecto, string? Cliente, DateOnly? FechaDesde, DateOnly? FechaHasta,
    string UsuarioEmail, string? UsuarioNombre, DateTime AsignadoEn, string AsignadoPor);

public sealed record AsignarUsuariosRequest(List<string> Usuarios);

public sealed record AsignarProyectosRequest(List<int> Proyectos);

public sealed record CambiosAsignacion(int Altas, int Bajas);

/// <summary>
/// Asignación de proyectos generales a usuarios. Las operaciones PUT fijan el conjunto completo
/// (lo que no venga en la lista se desasigna). Desasignar no borra horas ya imputadas.
/// </summary>
[ApiController]
[Route("api/admin/asignaciones")]
[Authorize(Roles = Roles.Admin)]
public sealed class AsignacionesController(
    HorasDbContext db, IntranetDirectory directory, CurrentUser user, AuditService audit) : ControllerBase
{
    private static readonly TableColumn<AsignacionRow>[] Columns =
    [
        new("codigo", "Código", a => a.Codigo),
        new("proyecto", "Proyecto", a => a.Proyecto),
        new("cliente", "Cliente", a => a.Cliente),
        new("usuarioNombre", "Usuario", a => a.UsuarioNombre ?? a.UsuarioEmail),
        new("usuarioEmail", "Email", a => a.UsuarioEmail),
        new("fechaDesde", "Válido desde", a => a.FechaDesde),
        new("fechaHasta", "Válido hasta", a => a.FechaHasta),
        new("asignadoEn", "Asignado", a => a.AsignadoEn),
    ];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var rows = await db.ProyectoUsuarios.AsNoTracking()
            .Select(a => new AsignacionRow(a.ProyectoId, a.Proyecto.Codigo, a.Proyecto.Nombre, a.Proyecto.Cliente, a.Proyecto.FechaDesde,
                a.Proyecto.FechaHasta, a.UsuarioEmail, a.UsuarioNombre, a.AsignadoEn, a.AsignadoPor))
            .ToListAsync(ct);
        return TableEngine.Respond(Request, rows, Columns, "Asignaciones");
    }

    [HttpGet("proyecto/{proyectoId:int}")]
    public async Task<List<string>> UsuariosDeProyecto(int proyectoId, CancellationToken ct)
    {
        await GetGeneralAsync(proyectoId, ct);
        return await db.ProyectoUsuarios.Where(a => a.ProyectoId == proyectoId).Select(a => a.UsuarioEmail).ToListAsync(ct);
    }

    [HttpPut("proyecto/{proyectoId:int}")]
    public async Task<CambiosAsignacion> AsignarUsuarios(int proyectoId, [FromBody] AsignarUsuariosRequest request, CancellationToken ct)
    {
        var proyecto = await GetGeneralAsync(proyectoId, ct);
        var usuarios = await ValidarUsuariosAsync(request.Usuarios, ct);
        var actuales = await db.ProyectoUsuarios.Where(a => a.ProyectoId == proyectoId).ToListAsync(ct);

        var bajas = actuales.Where(a => !usuarios.ContainsKey(a.UsuarioEmail)).ToList();
        var altas = usuarios.Keys.Except(actuales.Select(a => a.UsuarioEmail)).ToList();

        db.ProyectoUsuarios.RemoveRange(bajas);
        db.ProyectoUsuarios.AddRange(altas.Select(email => Nueva(proyecto.Id, usuarios[email])));
        audit.Add("asignacion", $"proyecto:{proyecto.Id}", "asignar-usuarios",
            new { Usuarios = actuales.Select(a => a.UsuarioEmail) }, new { Usuarios = usuarios.Keys });
        await db.SaveChangesAsync(ct);
        return new CambiosAsignacion(altas.Count, bajas.Count);
    }

    [HttpGet("usuario/{email}")]
    public async Task<List<int>> ProyectosDeUsuario(string email, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return await db.ProyectoUsuarios.Where(a => a.UsuarioEmail == normalized).Select(a => a.ProyectoId).ToListAsync(ct);
    }

    [HttpPut("usuario/{email}")]
    public async Task<CambiosAsignacion> AsignarProyectos(string email, [FromBody] AsignarProyectosRequest request, CancellationToken ct)
    {
        var usuario = (await ValidarUsuariosAsync([email], ct)).Values.Single();
        var ids = request.Proyectos.Distinct().ToList();
        var generales = await db.Proyectos
            .Where(p => ids.Contains(p.Id) && p.Tipo == TipoProyecto.General)
            .Select(p => p.Id)
            .ToListAsync(ct);
        if (generales.Count != ids.Count)
        {
            throw ApiException.BadRequest("Solo se pueden asignar proyectos generales existentes.");
        }

        var actuales = await db.ProyectoUsuarios.Where(a => a.UsuarioEmail == usuario.Email).ToListAsync(ct);
        var bajas = actuales.Where(a => !ids.Contains(a.ProyectoId)).ToList();
        var altas = ids.Except(actuales.Select(a => a.ProyectoId)).ToList();

        db.ProyectoUsuarios.RemoveRange(bajas);
        db.ProyectoUsuarios.AddRange(altas.Select(id => Nueva(id, usuario)));
        audit.Add("asignacion", $"usuario:{usuario.Email}", "asignar-proyectos",
            new { Proyectos = actuales.Select(a => a.ProyectoId) }, new { Proyectos = ids });
        await db.SaveChangesAsync(ct);
        return new CambiosAsignacion(altas.Count, bajas.Count);
    }

    private ProyectoUsuario Nueva(int proyectoId, IntranetUser u) => new()
    {
        ProyectoId = proyectoId,
        UsuarioEmail = u.Email,
        UsuarioNombre = u.Nombre,
        AsignadoPor = user.RealEmail,
        AsignadoEn = DateTime.UtcNow,
    };

    private async Task<Proyecto> GetGeneralAsync(int id, CancellationToken ct)
    {
        var p = await db.Proyectos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ApiException.NotFound("El proyecto no existe.");
        if (p.Tipo != TipoProyecto.General)
        {
            throw ApiException.BadRequest("Solo los proyectos generales se asignan a usuarios.");
        }
        return p;
    }

    /// <summary>Todos deben ser usuarios con acceso a la aplicación según la Intranet.</summary>
    private async Task<Dictionary<string, IntranetUser>> ValidarUsuariosAsync(IEnumerable<string> emails, CancellationToken ct)
    {
        var result = new Dictionary<string, IntranetUser>();
        foreach (var email in emails.Select(e => e.Trim().ToLowerInvariant()).Distinct())
        {
            var u = await directory.FindUserAsync(email, ct);
            if (u is null || !u.Autorizado)
            {
                throw ApiException.BadRequest($"{email} no tiene acceso a Horas por proyecto en la Intranet.");
            }
            result[u.Email] = u;
        }
        return result;
    }
}
