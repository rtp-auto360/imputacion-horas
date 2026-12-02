using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Proyectos;

public sealed record ProyectoResumible(
    int Id, string? Codigo, string Nombre, string? Cliente, string? Fase, DateOnly? FechaDesde, DateOnly? FechaHasta, bool EsSupervisor);

public sealed record SituacionProyecto(
    int Id, string? Codigo, string Nombre, string? Cliente, string? Fase, DateOnly? FechaDesde, DateOnly? FechaHasta,
    string? SupervisorEmail, string? SupervisorNombre,
    int Personas, int PersonasConHoras, double Horas,
    double Presupuesto, string? TipoPresupuesto, double Saldo, string? SaldoPeriodo,
    bool VeTodasLasPersonas);

public sealed record PersonaProyectoRow(
    string Email, string? Nombre, bool Asignado, double Horas, int Dias, DateOnly? UltimaImputacion);

/// <summary>
/// "Resumen proyectos" (todos los usuarios): situación de un proyecto general y sus personas.
/// Proyectos visibles: admin → todos los generales; resto → los asignados y los que supervisa (sin mirar fechas).
/// Personas: admin y supervisor del proyecto ven a todos; un usuario normal, solo su fila.
/// Siempre sobre el usuario efectivo (respeta la impersonación).
/// </summary>
[ApiController]
[Route("api/resumen-proyectos")]
[Authorize]
public sealed class ResumenProyectosController(
    HorasDbContext db, CurrentUser user, ProyectosService proyectos, Calendario calendario) : ControllerBase
{
    private static readonly TableColumn<PersonaProyectoRow>[] Columns =
    [
        new("nombre", "Usuario", p => p.Nombre ?? p.Email),
        new("email", "Email", p => p.Email),
        new("asignado", "Asignado", p => p.Asignado),
        new("horas", "Horas imputadas", p => p.Horas),
        new("dias", "Días con horas", p => p.Dias),
        new("ultimaImputacion", "Última imputación", p => p.UltimaImputacion),
    ];

    /// <summary>Proyectos para el selector.</summary>
    [HttpGet("proyectos")]
    public async Task<List<ProyectoResumible>> Proyectos(CancellationToken ct)
    {
        var lista = await Visibles().AsNoTracking().ToListAsync(ct);
        return lista
            .OrderBy(p => p.Codigo, StringComparer.Create(Calendario.Es, true))
            .ThenBy(p => p.Fase ?? "", StringComparer.Create(Calendario.Es, true))
            .Select(p => new ProyectoResumible(p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, p.FechaDesde, p.FechaHasta,
                p.SupervisorEmail == user.Email))
            .ToList();
    }

    /// <summary>Situación del proyecto (cifras de todo el proyecto, para cualquiera que pueda verlo).</summary>
    [HttpGet("{id:int}")]
    public async Task<SituacionProyecto> Situacion(int id, CancellationToken ct)
    {
        var p = await GetVisibleAsync(id, ct);
        var horasPorPersona = await db.Imputaciones.AsNoTracking()
            .Where(i => i.ProyectoId == id)
            .GroupBy(i => i.UsuarioEmail)
            .Select(g => new { g.Key, Horas = g.Sum(i => i.HorasRectificadas) })
            .ToListAsync(ct);
        var asignados = await db.ProyectoUsuarios.AsNoTracking().Where(a => a.ProyectoId == id).Select(a => a.UsuarioEmail).ToListAsync(ct);
        var saldo = (await proyectos.SaldosAsync([(p.Id, p.Presupuesto, p.TipoPresupuesto)], calendario.Hoy, ct))[p.Id];

        return new SituacionProyecto(
            p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, p.FechaDesde, p.FechaHasta, p.SupervisorEmail, p.SupervisorNombre,
            Personas: asignados.Union(horasPorPersona.Select(h => h.Key)).Count(),
            PersonasConHoras: horasPorPersona.Count(h => h.Horas > 0),
            Horas: horasPorPersona.Sum(h => h.Horas),
            p.Presupuesto, p.TipoPresupuesto, saldo.Saldo, saldo.Periodo,
            VeTodasLasPersonas: VeTodos(p));
    }

    /// <summary>Personas del proyecto (asignadas o con horas). Usuario normal: solo su fila.</summary>
    [HttpGet("{id:int}/personas")]
    public async Task<IActionResult> Personas(int id, CancellationToken ct)
    {
        var p = await GetVisibleAsync(id, ct);
        var horas = await db.Imputaciones.AsNoTracking()
            .Where(i => i.ProyectoId == id)
            .GroupBy(i => new { i.UsuarioEmail })
            .Select(g => new
            {
                g.Key.UsuarioEmail,
                Nombre = g.Max(i => i.UsuarioNombre),
                Horas = g.Sum(i => i.HorasRectificadas),
                Dias = g.Count(i => i.HorasRectificadas > 0),
                Ultima = g.Max(i => (DateOnly?)i.Fecha),
            })
            .ToListAsync(ct);
        var asignados = await db.ProyectoUsuarios.AsNoTracking()
            .Where(a => a.ProyectoId == id)
            .Select(a => new { a.UsuarioEmail, a.UsuarioNombre })
            .ToListAsync(ct);

        var emails = asignados.Select(a => a.UsuarioEmail).Union(horas.Select(h => h.UsuarioEmail));
        if (!VeTodos(p))
        {
            emails = emails.Where(e => e == user.Email);
        }

        var rows = emails.Select(email =>
        {
            var h = horas.FirstOrDefault(x => x.UsuarioEmail == email);
            var a = asignados.FirstOrDefault(x => x.UsuarioEmail == email);
            return new PersonaProyectoRow(email, a?.UsuarioNombre ?? h?.Nombre, a is not null, h?.Horas ?? 0, h?.Dias ?? 0, h?.Ultima);
        }).ToList();

        var nombre = string.IsNullOrEmpty(p.Codigo) ? p.Nombre : $"{p.Codigo} personas";
        return TableEngine.Respond(Request, rows, Columns, nombre);
    }

    private bool VeTodos(Proyecto p) => user.IsAdmin || p.SupervisorEmail == user.Email;

    private IQueryable<Proyecto> Visibles()
    {
        var generales = db.Proyectos.Where(p => p.Tipo == TipoProyecto.General);
        if (user.IsAdmin)
        {
            return generales;
        }
        var email = user.Email;
        return generales.Where(p => p.SupervisorEmail == email || p.Asignaciones.Any(a => a.UsuarioEmail == email));
    }

    private async Task<Proyecto> GetVisibleAsync(int id, CancellationToken ct) =>
        await Visibles().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw ApiException.NotFound("El proyecto no existe o no tienes acceso a él.");
}
