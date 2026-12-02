using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Intranet;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Proyectos;

/// <param name="Presupuesto">Solo generales. null = conservar el actual (0 si es nuevo); así la importación desde Excel no lo pisa.</param>
/// <param name="TipoPresupuesto">Solo generales: C, A, S o M. null = conservar el actual (C si es nuevo).</param>
/// <param name="SupervisorEmail">Solo generales. null = conservar el actual; "" = quitar el supervisor.</param>
public sealed record ProyectoRequest(
    string? Codigo, string? Nombre, string? Cliente, string? Fase, string? Descripcion, DateOnly? FechaDesde, DateOnly? FechaHasta,
    double? Presupuesto = null,
    string? TipoPresupuesto = null,
    string? SupervisorEmail = null);

/// <summary>Fila de "Mis proyectos": personales propios y generales asignados. Horas = las del usuario.</summary>
/// <summary>Horas = las del usuario; Presupuesto y Saldo son del proyecto (todos los usuarios).</summary>
public sealed record MiProyectoRow(
    int Id, string? Codigo, string Nombre, string? Cliente, string? Fase, string? Descripcion, string Tipo,
    DateOnly? FechaDesde, DateOnly? FechaHasta, double Horas, double Presupuesto, double Saldo, string? SaldoPeriodo,
    bool Editable, bool Eliminable);

/// <summary>
/// "Contabilidad" de horas: Saldo = Presupuesto − horas vigentes (rectificadas) imputadas por todos los usuarios
/// en el periodo que marca el tipo de presupuesto (C: desde siempre; A: año; M: mes; S: semana lunes-domingo),
/// tomando el periodo que contiene la fecha de referencia. Sin presupuesto (0) el saldo es 0.
/// Se calcula siempre al vuelo: nunca se guarda ni se edita.
/// </summary>
public static class Contabilidad
{
    public static double Saldo(double presupuesto, double horasImputadas) =>
        presupuesto > 0 ? Math.Round(presupuesto - horasImputadas, 2) : 0;

    /// <summary>Rango de fechas cuyas horas cuentan para el saldo. (null, null) = desde siempre (tipo C o sin tipo).</summary>
    public static (DateOnly? Desde, DateOnly? Hasta) Periodo(string? tipo, DateOnly referencia) => tipo switch
    {
        TiposPresupuesto.Anual => (new DateOnly(referencia.Year, 1, 1), new DateOnly(referencia.Year, 12, 31)),
        TiposPresupuesto.Mensual => (Calendario.InicioMes(referencia), Calendario.FinMes(referencia)),
        TiposPresupuesto.Semanal => (Calendario.InicioSemana(referencia), Calendario.FinSemana(referencia)),
        _ => (null, null),
    };

    /// <summary>"total", "año 2026", "diciembre 2026", "semana del 30/11 al 06/12/2026".</summary>
    public static string TextoPeriodo(string? tipo, DateOnly referencia)
    {
        var (desde, hasta) = Periodo(tipo, referencia);
        return tipo switch
        {
            TiposPresupuesto.Anual => $"año {referencia.Year}",
            TiposPresupuesto.Mensual => $"{Calendario.Es.DateTimeFormat.GetMonthName(referencia.Month)} {referencia.Year}",
            TiposPresupuesto.Semanal => $"semana del {desde!.Value.ToString("dd/MM", Calendario.Es)} al {hasta!.Value.ToString("dd/MM/yyyy", Calendario.Es)}",
            _ => "total",
        };
    }

    /// <summary>Referencia del resumen anual: hoy si es el año en curso; si no, el último (año pasado) o el primer (año futuro) día del año.</summary>
    public static DateOnly ReferenciaAnual(int anio, DateOnly hoy) =>
        anio == hoy.Year ? hoy : anio < hoy.Year ? new DateOnly(anio, 12, 31) : new DateOnly(anio, 1, 1);
}

public sealed record SaldoProyecto(double Saldo, string? Periodo);

public sealed record ProyectoImputable(int Id, string? Codigo, string Nombre, string? Cliente, string? Fase, string Tipo, DateOnly? FechaDesde, DateOnly? FechaHasta);

/// <summary>Fila de gestión de proyectos (admin). Horas = todas las de todos los usuarios.</summary>
public sealed record ProyectoAdminRow(
    int Id, string? Codigo, string Nombre, string? Cliente, string? Fase, string? Descripcion, string Tipo,
    string? PropietarioEmail, string? PropietarioNombre, DateOnly? FechaDesde, DateOnly? FechaHasta, double Presupuesto,
    string? TipoPresupuesto, int Usuarios, double Horas, double Saldo, string? SaldoPeriodo, DateTime CreadoEn,
    string? SupervisorEmail, string? SupervisorNombre);

public sealed record ImpactoBorrado(int ProyectoId, string Nombre, int Imputaciones, double Horas, int Usuarios);

public sealed class ProyectosService(
    HorasDbContext db, CurrentUser user, AuditService audit, Calendario calendario, IntranetDirectory directory)
{
    public const string TextoGeneral = "General";
    public const string TextoPersonal = "Personal";

    public static string Texto(TipoProyecto tipo) => tipo == TipoProyecto.General ? TextoGeneral : TextoPersonal;

    /// <summary>Proyectos en los que el usuario efectivo puede trabajar: personales propios y generales asignados.</summary>
    public IQueryable<Proyecto> Accesibles(string email) => db.Proyectos.Where(p =>
        (p.Tipo == TipoProyecto.Personal && p.PropietarioEmail == email)
        || (p.Tipo == TipoProyecto.General && p.Asignaciones.Any(a => a.UsuarioEmail == email)));

    public async Task<Proyecto> GetAccesibleAsync(int id, CancellationToken ct) =>
        await Accesibles(user.Email).FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw ApiException.NotFound("El proyecto no existe o no tienes acceso a él.");

    // ---------- Usuario ----------

    public async Task<List<MiProyectoRow>> MisProyectosAsync(CancellationToken ct)
    {
        var proyectos = await Accesibles(user.Email).AsNoTracking().ToListAsync(ct);
        var horas = await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email)
            .GroupBy(i => i.ProyectoId)
            .Select(g => new { g.Key, Horas = g.Sum(i => i.HorasRectificadas), Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, ct);
        var saldos = await SaldosAsync(proyectos.Select(p => (p.Id, p.Presupuesto, p.TipoPresupuesto)), calendario.Hoy, ct);

        return proyectos.Select(p =>
        {
            horas.TryGetValue(p.Id, out var h);
            var personal = p.Tipo == TipoProyecto.Personal;
            return new MiProyectoRow(p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, p.Descripcion, Texto(p.Tipo),
                p.FechaDesde, p.FechaHasta, h?.Horas ?? 0,
                p.Presupuesto, saldos[p.Id].Saldo, saldos[p.Id].Periodo,
                personal, personal && (h?.Count ?? 0) == 0);
        }).ToList();
    }

    /// <summary>
    /// Saldo de cada proyecto en el periodo (según su tipo de presupuesto) que contiene <paramref name="referencia"/>.
    /// Una consulta por periodo distinto (como mucho 4: total, año, mes, semana).
    /// </summary>
    public async Task<Dictionary<int, SaldoProyecto>> SaldosAsync(
        IEnumerable<(int Id, double Presupuesto, string? Tipo)> proyectos, DateOnly referencia, CancellationToken ct)
    {
        var lista = proyectos.DistinctBy(p => p.Id).ToList();
        var result = lista.Where(p => p.Presupuesto <= 0).ToDictionary(p => p.Id, _ => new SaldoProyecto(0, null));

        foreach (var grupo in lista.Where(p => p.Presupuesto > 0).GroupBy(p => Contabilidad.Periodo(p.Tipo, referencia)))
        {
            var ids = grupo.Select(p => p.Id).ToList();
            var (desde, hasta) = grupo.Key;
            var query = db.Imputaciones.AsNoTracking().Where(i => ids.Contains(i.ProyectoId));
            if (desde is { } d && hasta is { } h)
            {
                query = query.Where(i => i.Fecha >= d && i.Fecha <= h);
            }
            var horas = await query
                .GroupBy(i => i.ProyectoId)
                .Select(g => new { g.Key, Horas = g.Sum(i => i.HorasRectificadas) })
                .ToDictionaryAsync(x => x.Key, x => x.Horas, ct);

            foreach (var p in grupo)
            {
                result[p.Id] = new SaldoProyecto(
                    Contabilidad.Saldo(p.Presupuesto, horas.GetValueOrDefault(p.Id)),
                    Contabilidad.TextoPeriodo(p.Tipo, referencia));
            }
        }
        return result;
    }

    /// <summary>Proyectos para el selector de "Añadir imputación". Con fecha, solo los válidos ese día.</summary>
    public async Task<List<ProyectoImputable>> ImputablesAsync(DateOnly? fecha, CancellationToken ct)
    {
        var query = Accesibles(user.Email).AsNoTracking();
        if (fecha is { } f)
        {
            query = query.Where(p => p.Tipo == TipoProyecto.Personal
                || ((p.FechaDesde == null || p.FechaDesde <= f) && (p.FechaHasta == null || p.FechaHasta >= f)));
        }
        var list = await query.ToListAsync(ct);
        return list
            .OrderBy(p => p.Nombre, StringComparer.Create(Calendario.Es, true))
            .Select(p => new ProyectoImputable(p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, Texto(p.Tipo), p.FechaDesde, p.FechaHasta))
            .ToList();
    }

    public async Task<Proyecto> CrearPersonalAsync(ProyectoRequest r, CancellationToken ct)
    {
        var p = new Proyecto
        {
            Tipo = TipoProyecto.Personal,
            PropietarioEmail = user.Email,
            PropietarioNombre = user.Nombre,
            CreadoPor = user.RealEmail,
            CreadoEn = DateTime.UtcNow,
        };
        Aplicar(p, r);
        db.Proyectos.Add(p);
        await GuardarConAuditoriaAsync(p, "crear", null, ct);
        return p;
    }

    public async Task<Proyecto> ModificarPersonalPropioAsync(int id, ProyectoRequest r, CancellationToken ct)
    {
        var p = await db.Proyectos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || p.Tipo != TipoProyecto.Personal || p.PropietarioEmail != user.Email)
        {
            throw ApiException.NotFound("El proyecto no existe o no es uno de tus proyectos personales.");
        }
        return await ModificarAsync(p, r, ct);
    }

    public async Task EliminarPersonalPropioAsync(int id, CancellationToken ct)
    {
        var p = await db.Proyectos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || p.Tipo != TipoProyecto.Personal || p.PropietarioEmail != user.Email)
        {
            throw ApiException.NotFound("El proyecto no existe o no es uno de tus proyectos personales.");
        }

        var impacto = await ImpactoAsync(p, ct);
        if (impacto.Imputaciones > 0)
        {
            throw ApiException.Conflict(
                $"No puedes eliminar el proyecto porque tiene {Calendario.Texto(impacto.Horas)} h imputadas.");
        }

        db.Proyectos.Remove(p);
        audit.Add("proyecto", p.Id, "eliminar", Snapshot(p), null);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Admin ----------

    public async Task<List<ProyectoAdminRow>> AdminListAsync(TipoProyecto tipo, string? propietario, CancellationToken ct)
    {
        var query = db.Proyectos.AsNoTracking().Where(p => p.Tipo == tipo);
        if (!string.IsNullOrWhiteSpace(propietario))
        {
            var email = propietario.Trim().ToLowerInvariant();
            query = query.Where(p => p.PropietarioEmail == email);
        }

        var filas = await query
            .Select(p => new
            {
                Proyecto = p,
                Usuarios = p.Asignaciones.Count(),
                Horas = p.Imputaciones.Sum(i => (double?)i.HorasRectificadas) ?? 0,
            })
            .ToListAsync(ct);

        var saldos = await SaldosAsync(
            filas.Select(f => (f.Proyecto.Id, f.Proyecto.Presupuesto, f.Proyecto.TipoPresupuesto)), calendario.Hoy, ct);
        return filas.Select(f =>
        {
            var p = f.Proyecto;
            return new ProyectoAdminRow(
                p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, p.Descripcion, Texto(p.Tipo),
                p.PropietarioEmail, p.PropietarioNombre, p.FechaDesde, p.FechaHasta, p.Presupuesto,
                p.TipoPresupuesto, f.Usuarios, f.Horas, saldos[p.Id].Saldo, saldos[p.Id].Periodo, p.CreadoEn,
                p.SupervisorEmail, p.SupervisorNombre);
        }).ToList();
    }

    public async Task<Proyecto> CrearGeneralAsync(ProyectoRequest r, CancellationToken ct)
    {
        var p = new Proyecto { Tipo = TipoProyecto.General, CreadoPor = user.RealEmail, CreadoEn = DateTime.UtcNow };
        Aplicar(p, r);
        await AplicarSupervisorAsync(p, r.SupervisorEmail, ct);
        await ComprobarCodigoGeneralUnicoAsync(p.Codigo!, p.Fase, null, ct);
        db.Proyectos.Add(p);
        await GuardarConAuditoriaAsync(p, "crear", null, ct);
        return p;
    }

    /// <summary>El admin modifica cualquier proyecto (general o personal).</summary>
    public async Task<Proyecto> ModificarAdminAsync(int id, ProyectoRequest r, CancellationToken ct)
    {
        var p = await db.Proyectos.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ApiException.NotFound("El proyecto no existe.");
        return await ModificarAsync(p, r, ct);
    }

    public async Task<ImpactoBorrado> ImpactoAsync(int id, CancellationToken ct)
    {
        var p = await db.Proyectos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ApiException.NotFound("El proyecto no existe.");
        return await ImpactoAsync(p, ct);
    }

    /// <summary>
    /// Borrado de admin. Si el proyecto tiene imputaciones exige confirmar=true (el front muestra antes
    /// las horas afectadas con ImpactoAsync) y borra imputaciones y proyecto en la misma transacción.
    /// </summary>
    public async Task<ImpactoBorrado> EliminarAdminAsync(int id, bool confirmar, CancellationToken ct)
    {
        var p = await db.Proyectos.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ApiException.NotFound("El proyecto no existe.");
        var impacto = await ImpactoAsync(p, ct);
        if (impacto.Imputaciones > 0 && !confirmar)
        {
            throw ApiException.Conflict(
                $"El proyecto tiene {Calendario.Texto(impacto.Horas)} h imputadas por {impacto.Usuarios} usuario(s). Confirma para eliminarlo junto con sus imputaciones.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Imputaciones.Where(i => i.ProyectoId == id).ExecuteDeleteAsync(ct);
        db.Proyectos.Remove(p);
        audit.Add("proyecto", p.Id, "eliminar", new { Proyecto = Snapshot(p), impacto.Imputaciones, impacto.Horas }, null);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return impacto;
    }

    // ---------- Comunes ----------

    private async Task<Proyecto> ModificarAsync(Proyecto p, ProyectoRequest r, CancellationToken ct)
    {
        var antes = Snapshot(p);
        Aplicar(p, r);
        if (p.Tipo == TipoProyecto.General)
        {
            await AplicarSupervisorAsync(p, r.SupervisorEmail, ct);
            await ComprobarCodigoGeneralUnicoAsync(p.Codigo!, p.Fase, p.Id, ct);
            await ComprobarRangoAsync(p, ct);
        }
        p.ModificadoPor = user.RealEmail;
        p.ModificadoEn = DateTime.UtcNow;
        await GuardarConAuditoriaAsync(p, "modificar", antes, ct);
        return p;
    }

    public const double MaxPresupuesto = 1_000_000;

    /// <summary>
    /// Supervisor de un general: null = no tocar, "" = quitarlo; si no, debe ser un usuario de la Intranet
    /// con acceso a la aplicación. Se guarda el nombre como snapshot.
    /// </summary>
    private async Task AplicarSupervisorAsync(Proyecto p, string? email, CancellationToken ct)
    {
        if (email is null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(email))
        {
            p.SupervisorEmail = null;
            p.SupervisorNombre = null;
            return;
        }

        var normalized = email.Trim().ToLowerInvariant();
        if (normalized == p.SupervisorEmail)
        {
            return; // sin cambios: no se revalida (puede haber perdido el acceso después)
        }
        var u = await directory.FindUserAsync(normalized, ct);
        if (u is null || !u.Autorizado)
        {
            throw ApiException.BadRequest($"{normalized} no puede ser supervisor: no tiene acceso a Horas por proyecto en la Intranet.");
        }
        p.SupervisorEmail = u.Email;
        p.SupervisorNombre = u.Nombre;
    }

    internal static void Aplicar(Proyecto p, ProyectoRequest r)
    {
        var nombre = r.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre))
        {
            throw ApiException.BadRequest("El nombre del proyecto es obligatorio.");
        }
        if (nombre.Length > 200)
        {
            throw ApiException.BadRequest("El nombre no puede superar 200 caracteres.");
        }
        var descripcion = string.IsNullOrWhiteSpace(r.Descripcion) ? null : r.Descripcion.Trim();
        if (descripcion?.Length > 2000)
        {
            throw ApiException.BadRequest("La descripción no puede superar 2000 caracteres.");
        }

        p.Codigo = ProyectoCodigo.Normalizar(r.Codigo, p.Tipo);
        p.Cliente = TextoOpcional(r.Cliente, "El cliente", 200);
        p.Fase = TextoOpcional(r.Fase, "La fase", 200);
        p.Nombre = nombre;
        p.Descripcion = descripcion;

        if (p.Tipo == TipoProyecto.General)
        {
            if (r.FechaDesde is null)
            {
                throw ApiException.BadRequest("La fecha de inicio de validez es obligatoria en los proyectos generales.");
            }
            if (r.FechaHasta is { } hasta && hasta < r.FechaDesde)
            {
                throw ApiException.BadRequest("La fecha de fin de validez no puede ser anterior a la de inicio.");
            }
            p.FechaDesde = r.FechaDesde;
            p.FechaHasta = r.FechaHasta;

            if (r.Presupuesto is { } presupuesto)
            {
                if (double.IsNaN(presupuesto) || presupuesto < 0 || presupuesto > MaxPresupuesto)
                {
                    throw ApiException.BadRequest($"El presupuesto debe ser un número de horas entre 0 y {MaxPresupuesto:N0}.");
                }
                p.Presupuesto = Math.Round(presupuesto, 2);
            }

            if (r.TipoPresupuesto is { } tipo)
            {
                tipo = tipo.Trim().ToUpperInvariant();
                if (!TiposPresupuesto.EsValido(tipo))
                {
                    throw ApiException.BadRequest("El tipo de presupuesto debe ser C (cerrado), A (anual), S (semanal) o M (mensual).");
                }
                p.TipoPresupuesto = tipo;
            }
            p.TipoPresupuesto ??= TiposPresupuesto.PorDefecto;
        }
        else
        {
            p.FechaDesde = null;
            p.FechaHasta = null;
            p.Presupuesto = 0;
            p.TipoPresupuesto = null;
            p.SupervisorEmail = null;
            p.SupervisorNombre = null;
        }
    }

    private static string? TextoOpcional(string? valor, string campo, int max)
    {
        var v = string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        if (v?.Length > max)
        {
            throw ApiException.BadRequest($"{campo} no puede superar {max} caracteres.");
        }
        return v;
    }

    /// <summary>En generales, código + fase es único (un mismo código puede tener varias fases).</summary>
    internal async Task ComprobarCodigoGeneralUnicoAsync(string codigo, string? fase, int? excluirId, CancellationToken ct)
    {
        var existe = await db.Proyectos.AnyAsync(
            x => x.Tipo == TipoProyecto.General && x.Codigo == codigo && (x.Fase ?? "") == (fase ?? "") && x.Id != excluirId, ct);
        if (existe)
        {
            throw ApiException.Conflict(fase is null
                ? $"Ya existe un proyecto general con el código {codigo} sin fase."
                : $"Ya existe un proyecto general con el código {codigo} y la fase «{fase}».");
        }
    }

    /// <summary>No se permite un rango de validez que deje fuera horas ya imputadas.</summary>
    internal async Task ComprobarRangoAsync(Proyecto p, CancellationToken ct)
    {
        var desde = p.FechaDesde;
        var hasta = p.FechaHasta;
        var fuera = await db.Imputaciones
            .Where(i => i.ProyectoId == p.Id && ((desde != null && i.Fecha < desde) || (hasta != null && i.Fecha > hasta)))
            .Select(i => i.Fecha)
            .ToListAsync(ct);
        if (fuera.Count > 0)
        {
            throw ApiException.Conflict(
                $"Hay {fuera.Count} imputación(es) fuera del nuevo rango (entre {Calendario.Texto(fuera.Min())} y {Calendario.Texto(fuera.Max())}). Ajusta las fechas o elimina antes esas imputaciones.");
        }
    }

    private async Task<ImpactoBorrado> ImpactoAsync(Proyecto p, CancellationToken ct)
    {
        var stats = await db.Imputaciones.AsNoTracking()
            .Where(i => i.ProyectoId == p.Id)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Horas = g.Sum(i => i.HorasRectificadas), Usuarios = g.Select(i => i.UsuarioEmail).Distinct().Count() })
            .FirstOrDefaultAsync(ct);
        return new ImpactoBorrado(p.Id, p.Nombre, stats?.Count ?? 0, stats?.Horas ?? 0, stats?.Usuarios ?? 0);
    }

    private async Task GuardarConAuditoriaAsync(Proyecto p, string accion, object? antes, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        audit.Add("proyecto", p.Id, accion, antes, Snapshot(p));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    internal static object Snapshot(Proyecto p) => new
    {
        p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, p.Descripcion, Tipo = Texto(p.Tipo), p.PropietarioEmail, p.FechaDesde, p.FechaHasta, p.Presupuesto, p.TipoPresupuesto, p.SupervisorEmail,
    };
}
