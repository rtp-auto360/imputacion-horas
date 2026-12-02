using System.Globalization;
using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Configuracion;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Proyectos;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Imputaciones;

public sealed record CrearImputacionRequest(int ProyectoId, DateOnly Fecha, double Horas);

/// <summary>Horas null o 0 = borrar la imputación de ese día.</summary>
public sealed record DiaRequest(DateOnly Fecha, double? Horas);

public sealed record GuardarDiasRequest(List<DiaRequest> Dias);

public sealed record DiaDto(int Id, DateOnly Fecha, double Horas, double HorasImputadas, bool Rectificada);

public sealed record ProyectoPeriodoDto(
    int ProyectoId, string? Codigo, string Nombre, string? Cliente, string? Fase, string Tipo, DateOnly? FechaDesde, DateOnly? FechaHasta,
    double Horas, double HorasImputadas, List<DiaDto> Dias);

public sealed record TotalDiaDto(DateOnly Fecha, double Horas);

public sealed record ResumenPeriodoDto(
    DateOnly Desde, DateOnly Hasta, double Total, List<ProyectoPeriodoDto> Proyectos, List<TotalDiaDto> TotalesDia);

public sealed record ContextoDto(
    int ProyectoId, string? Codigo, string Nombre, string Tipo, DateOnly? FechaDesde, DateOnly? FechaHasta,
    DateOnly Fecha, double HorasSemana, double HorasMes, double HorasTotal,
    double HorasDiaProyecto, double HorasDiaTotal, bool DiaRectificado, double MaxHorasDia, bool PermitirFinDeSemana,
    double Presupuesto, double Saldo, string? SaldoPeriodo);

public sealed record PeriodoAnual(int Indice, string Etiqueta, DateOnly Desde, DateOnly Hasta);

/// <summary>Total = horas del usuario en el año; Presupuesto y Saldo son globales del proyecto (todos los usuarios, desde siempre).</summary>
public sealed record FilaAnual(int ProyectoId, string? Codigo, string Nombre, string? Fase, string Tipo, double[] Valores, double Total, double Presupuesto, double Saldo, string? SaldoPeriodo);

public sealed record ResumenAnualDto(int Anio, string Agrupacion, List<PeriodoAnual> Periodos, List<FilaAnual> Filas, double[] Totales, double Total);

/// <summary>
/// Imputaciones del usuario efectivo (el impersonado, si lo hay). Las reglas de negocio están en CLAUDE.md.
/// Todos los totales usan HorasRectificadas (valor vigente).
/// </summary>
public sealed class ImputacionesService(
    HorasDbContext db, CurrentUser user, AuditService audit, ConfiguracionService config,
    Calendario calendario, ProyectosService proyectos)
{
    private const int MaxDiasPeriodo = 62;

    public async Task<int> CrearAsync(CrearImputacionRequest r, CancellationToken ct)
    {
        var proyecto = await proyectos.GetAccesibleAsync(r.ProyectoId, ct);
        var existe = await db.Imputaciones.AnyAsync(
            i => i.ProyectoId == r.ProyectoId && i.UsuarioEmail == user.Email && i.Fecha == r.Fecha, ct);
        if (existe)
        {
            throw ApiException.Conflict(
                $"Ya tienes horas imputadas en {proyecto.Nombre} el {Calendario.Texto(r.Fecha)}. Modifica esa imputación en lugar de crear otra.");
        }

        var reglas = await config.GetAsync(ct);
        var otras = await HorasOtrosProyectosAsync([r.Fecha], r.ProyectoId, ct);
        Validar(proyecto, r.Fecha, r.Horas, otras.GetValueOrDefault(r.Fecha), reglas);

        var imp = Nueva(proyecto.Id, r.Fecha, r.Horas);
        db.Imputaciones.Add(imp);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await GuardarAsync(ct);
        audit.Add("imputacion", imp.Id, "crear", null, Snapshot(imp));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return imp.Id;
    }

    /// <summary>
    /// Fija las horas de un proyecto en varios días (modal "Modificar": rejilla semanal o lista mensual).
    /// Crea, modifica o borra según corresponda. Todo o nada.
    /// </summary>
    public async Task GuardarDiasAsync(int proyectoId, GuardarDiasRequest r, CancellationToken ct)
    {
        if (r.Dias.Count == 0)
        {
            return;
        }
        if (r.Dias.Select(d => d.Fecha).Distinct().Count() != r.Dias.Count)
        {
            throw ApiException.BadRequest("Hay días repetidos en la petición.");
        }
        if (r.Dias.Count > MaxDiasPeriodo)
        {
            throw ApiException.BadRequest($"Se pueden guardar como máximo {MaxDiasPeriodo} días a la vez.");
        }

        var proyecto = await proyectos.GetAccesibleAsync(proyectoId, ct);
        var fechas = r.Dias.Select(d => d.Fecha).ToList();
        var existentes = await db.Imputaciones
            .Where(i => i.ProyectoId == proyectoId && i.UsuarioEmail == user.Email && fechas.Contains(i.Fecha))
            .ToDictionaryAsync(i => i.Fecha, ct);
        var otras = await HorasOtrosProyectosAsync(fechas, proyectoId, ct);
        var reglas = await config.GetAsync(ct);

        foreach (var dia in r.Dias.OrderBy(d => d.Fecha))
        {
            var horas = dia.Horas ?? 0;
            existentes.TryGetValue(dia.Fecha, out var actual);

            if (actual is not null && Iguales(actual.HorasRectificadas, horas))
            {
                continue; // sin cambios
            }
            if (actual?.RectificadoEn is not null)
            {
                throw ApiException.Conflict(
                    $"La imputación del {Calendario.Texto(dia.Fecha)} fue rectificada por un administrador y no se puede modificar.");
            }

            if (horas == 0)
            {
                if (actual is not null)
                {
                    db.Imputaciones.Remove(actual);
                    audit.Add("imputacion", actual.Id, "eliminar", Snapshot(actual), null);
                }
                continue;
            }

            Validar(proyecto, dia.Fecha, horas, otras.GetValueOrDefault(dia.Fecha), reglas);
            if (actual is null)
            {
                var imp = Nueva(proyectoId, dia.Fecha, horas);
                db.Imputaciones.Add(imp);
                audit.Add("imputacion", $"{proyectoId}:{dia.Fecha:yyyy-MM-dd}", "crear", null, Snapshot(imp));
            }
            else
            {
                var antes = Snapshot(actual);
                actual.HorasImputadas = horas;
                actual.HorasRectificadas = horas;
                actual.ModificadoPor = user.RealEmail;
                actual.ModificadoEn = DateTime.UtcNow;
                audit.Add("imputacion", actual.Id, "modificar", antes, Snapshot(actual));
            }
        }

        await GuardarAsync(ct);
    }

    public async Task EliminarAsync(int id, CancellationToken ct)
    {
        var imp = await db.Imputaciones.FirstOrDefaultAsync(i => i.Id == id && i.UsuarioEmail == user.Email, ct)
            ?? throw ApiException.NotFound("La imputación no existe.");
        ComprobarNoRectificada(imp);
        db.Imputaciones.Remove(imp);
        audit.Add("imputacion", imp.Id, "eliminar", Snapshot(imp), null);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Borra las imputaciones de un proyecto en un rango (p.ej. la semana visible). Todo o nada.</summary>
    public async Task<int> EliminarRangoAsync(int proyectoId, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        ValidarRango(desde, hasta);
        var imps = await db.Imputaciones
            .Where(i => i.ProyectoId == proyectoId && i.UsuarioEmail == user.Email && i.Fecha >= desde && i.Fecha <= hasta)
            .ToListAsync(ct);
        foreach (var imp in imps)
        {
            ComprobarNoRectificada(imp);
        }

        db.Imputaciones.RemoveRange(imps);
        audit.Add("imputacion", $"{proyectoId}:{desde:yyyy-MM-dd}..{hasta:yyyy-MM-dd}", "eliminar-rango",
            imps.Select(Snapshot).ToList(), null);
        await db.SaveChangesAsync(ct);
        return imps.Count;
    }

    /// <summary>
    /// Vista semanal/mensual: proyectos con horas en el periodo y proyectos imputables en él (con 0 h),
    /// con el detalle por día.
    /// </summary>
    public async Task<ResumenPeriodoDto> ResumenAsync(DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        ValidarRango(desde, hasta);
        var imps = await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email && i.Fecha >= desde && i.Fecha <= hasta)
            .ToListAsync(ct);
        var idsConHoras = imps.Select(i => i.ProyectoId).Distinct().ToList();

        var lista = await proyectos.Accesibles(user.Email).AsNoTracking()
            .Where(p => p.Tipo == TipoProyecto.Personal
                || ((p.FechaDesde == null || p.FechaDesde <= hasta) && (p.FechaHasta == null || p.FechaHasta >= desde)))
            .ToListAsync(ct);
        var faltan = idsConHoras.Except(lista.Select(p => p.Id)).ToList();
        if (faltan.Count > 0)
        {
            // Proyectos con horas a los que ya no tiene acceso (p.ej. desasignado): se muestran igualmente.
            lista.AddRange(await db.Proyectos.AsNoTracking().Where(p => faltan.Contains(p.Id)).ToListAsync(ct));
        }

        var porProyecto = imps.ToLookup(i => i.ProyectoId);
        var filas = lista
            .Select(p =>
            {
                var dias = porProyecto[p.Id].OrderBy(i => i.Fecha).Select(ToDia).ToList();
                return new ProyectoPeriodoDto(p.Id, p.Codigo, p.Nombre, p.Cliente, p.Fase, ProyectosService.Texto(p.Tipo), p.FechaDesde, p.FechaHasta,
                    dias.Sum(d => d.Horas), dias.Sum(d => d.HorasImputadas), dias);
            })
            .OrderByDescending(f => f.Horas > 0)
            .ThenBy(f => f.Nombre, StringComparer.Create(Calendario.Es, true))
            .ToList();

        var totalesDia = imps.GroupBy(i => i.Fecha).OrderBy(g => g.Key)
            .Select(g => new TotalDiaDto(g.Key, g.Sum(i => i.HorasRectificadas))).ToList();
        return new ResumenPeriodoDto(desde, hasta, imps.Sum(i => i.HorasRectificadas), filas, totalesDia);
    }

    /// <summary>Información del modal de añadir/modificar: horas de la semana, mes y total del proyecto.</summary>
    public async Task<ContextoDto> ContextoAsync(int proyectoId, DateOnly fecha, CancellationToken ct)
    {
        var p = await proyectos.GetAccesibleAsync(proyectoId, ct);
        var reglas = await config.GetAsync(ct);
        var (semIni, semFin) = (Calendario.InicioSemana(fecha), Calendario.FinSemana(fecha));
        var (mesIni, mesFin) = (Calendario.InicioMes(fecha), Calendario.FinMes(fecha));

        var delProyecto = await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email && i.ProyectoId == proyectoId)
            .Select(i => new { i.Fecha, i.HorasRectificadas, i.RectificadoEn })
            .ToListAsync(ct);
        var diaTotal = await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email && i.Fecha == fecha)
            .SumAsync(i => i.HorasRectificadas, ct);
        var delDia = delProyecto.FirstOrDefault(i => i.Fecha == fecha);
        var saldo = (await proyectos.SaldosAsync([(p.Id, p.Presupuesto, p.TipoPresupuesto)], calendario.Hoy, ct))[p.Id];

        return new ContextoDto(p.Id, p.Codigo, p.Nombre, ProyectosService.Texto(p.Tipo), p.FechaDesde, p.FechaHasta, fecha,
            delProyecto.Where(i => i.Fecha >= semIni && i.Fecha <= semFin).Sum(i => i.HorasRectificadas),
            delProyecto.Where(i => i.Fecha >= mesIni && i.Fecha <= mesFin).Sum(i => i.HorasRectificadas),
            delProyecto.Sum(i => i.HorasRectificadas),
            delDia?.HorasRectificadas ?? 0,
            diaTotal,
            delDia?.RectificadoEn is not null,
            reglas.MaxHorasDia,
            reglas.PermitirFinDeSemana,
            p.Presupuesto,
            saldo.Saldo,
            saldo.Periodo);
    }

    /// <summary>Resumen anual por proyecto, por meses (12) o semanas ISO del año ISO.</summary>
    public async Task<ResumenAnualDto> AnualAsync(int anio, string agrupacion, CancellationToken ct)
    {
        if (anio < 2000 || anio > 2100)
        {
            throw ApiException.BadRequest("Año no válido.");
        }
        var porSemana = string.Equals(agrupacion, "semana", StringComparison.OrdinalIgnoreCase);

        List<PeriodoAnual> periodos;
        if (porSemana)
        {
            var inicio = DateOnly.FromDateTime(ISOWeek.GetYearStart(anio));
            var semanas = ISOWeek.GetWeeksInYear(anio);
            periodos = Enumerable.Range(0, semanas)
                .Select(w => new PeriodoAnual(w, $"S{w + 1}", inicio.AddDays(7 * w), inicio.AddDays(7 * w + 6)))
                .ToList();
        }
        else
        {
            periodos = Enumerable.Range(1, 12)
                .Select(m => new DateOnly(anio, m, 1))
                .Select(d => new PeriodoAnual(d.Month - 1, Calendario.Es.DateTimeFormat.GetAbbreviatedMonthName(d.Month).TrimEnd('.'), d, Calendario.FinMes(d)))
                .ToList();
        }

        var desde = periodos[0].Desde;
        var hasta = periodos[^1].Hasta;
        var imps = await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email && i.Fecha >= desde && i.Fecha <= hasta)
            .Select(i => new { i.ProyectoId, i.Fecha, i.HorasRectificadas, i.Proyecto.Codigo, i.Proyecto.Nombre, i.Proyecto.Fase, i.Proyecto.Tipo, i.Proyecto.Presupuesto, i.Proyecto.TipoPresupuesto })
            .ToListAsync(ct);
        var saldos = await proyectos.SaldosAsync(
            imps.Select(i => (i.ProyectoId, i.Presupuesto, i.TipoPresupuesto)), Contabilidad.ReferenciaAnual(anio, calendario.Hoy), ct);

        int Indice(DateOnly f) => porSemana ? (f.DayNumber - desde.DayNumber) / 7 : f.Month - 1;

        var filas = imps
            .GroupBy(i => new { i.ProyectoId, i.Codigo, i.Nombre, i.Fase, i.Tipo, i.Presupuesto })
            .Select(g =>
            {
                var valores = new double[periodos.Count];
                foreach (var i in g)
                {
                    valores[Indice(i.Fecha)] += i.HorasRectificadas;
                }
                return new FilaAnual(g.Key.ProyectoId, g.Key.Codigo, g.Key.Nombre, g.Key.Fase, ProyectosService.Texto(g.Key.Tipo), valores, valores.Sum(),
                    g.Key.Presupuesto, saldos[g.Key.ProyectoId].Saldo, saldos[g.Key.ProyectoId].Periodo);
            })
            .OrderBy(f => f.Nombre, StringComparer.Create(Calendario.Es, true))
            .ToList();

        var totales = new double[periodos.Count];
        foreach (var f in filas)
        {
            for (var k = 0; k < totales.Length; k++)
            {
                totales[k] += f.Valores[k];
            }
        }
        return new ResumenAnualDto(anio, porSemana ? "semana" : "mes", periodos, filas, totales, totales.Sum());
    }

    // ---------- Reglas ----------

    private void Validar(Proyecto p, DateOnly fecha, double horas, double otrasDelDia, AjustesApp reglas)
    {
        if (horas <= 0 || !Calendario.EsMultiploDeMedia(horas))
        {
            throw ApiException.BadRequest("Las horas deben ser mayores que 0 y en fracciones de 0,5.");
        }
        if (fecha > calendario.Hoy)
        {
            throw ApiException.BadRequest($"No se pueden imputar horas en fechas futuras ({Calendario.Texto(fecha)}).");
        }
        if (!reglas.PermitirFinDeSemana && Calendario.EsFinDeSemana(fecha))
        {
            throw ApiException.BadRequest($"No se permite imputar horas en fin de semana ({Calendario.Texto(fecha)}).");
        }
        if (p.Tipo == TipoProyecto.General
            && ((p.FechaDesde is { } d && fecha < d) || (p.FechaHasta is { } h && fecha > h)))
        {
            var rango = p.FechaHasta is { } fin
                ? $"del {Calendario.Texto(p.FechaDesde!.Value)} al {Calendario.Texto(fin)}"
                : $"desde el {Calendario.Texto(p.FechaDesde!.Value)}";
            throw ApiException.BadRequest($"El proyecto {p.Nombre} solo admite imputaciones {rango}.");
        }
        if (otrasDelDia + horas > reglas.MaxHorasDia + 1e-9)
        {
            throw ApiException.BadRequest(
                $"El {Calendario.Texto(fecha)} ya tienes {Calendario.Texto(otrasDelDia)} h en otros proyectos: con {Calendario.Texto(horas)} h superarías el máximo de {Calendario.Texto(reglas.MaxHorasDia)} h diarias.");
        }
    }

    private static void ComprobarNoRectificada(Imputacion imp)
    {
        if (imp.RectificadoEn is not null)
        {
            throw ApiException.Conflict(
                $"La imputación del {Calendario.Texto(imp.Fecha)} fue rectificada por un administrador y no se puede modificar ni eliminar.");
        }
    }

    private static void ValidarRango(DateOnly desde, DateOnly hasta)
    {
        if (hasta < desde)
        {
            throw ApiException.BadRequest("La fecha final no puede ser anterior a la inicial.");
        }
        if (hasta.DayNumber - desde.DayNumber + 1 > MaxDiasPeriodo)
        {
            throw ApiException.BadRequest($"El periodo no puede superar {MaxDiasPeriodo} días.");
        }
    }

    private async Task<Dictionary<DateOnly, double>> HorasOtrosProyectosAsync(List<DateOnly> fechas, int proyectoId, CancellationToken ct) =>
        await db.Imputaciones.AsNoTracking()
            .Where(i => i.UsuarioEmail == user.Email && i.ProyectoId != proyectoId && fechas.Contains(i.Fecha))
            .GroupBy(i => i.Fecha)
            .Select(g => new { g.Key, Horas = g.Sum(i => i.HorasRectificadas) })
            .ToDictionaryAsync(x => x.Key, x => x.Horas, ct);

    private Imputacion Nueva(int proyectoId, DateOnly fecha, double horas) => new()
    {
        ProyectoId = proyectoId,
        UsuarioEmail = user.Email,
        UsuarioNombre = user.Nombre,
        Fecha = fecha,
        HorasImputadas = horas,
        HorasRectificadas = horas,
        CreadoPor = user.RealEmail,
        CreadoEn = DateTime.UtcNow,
    };

    /// <summary>SaveChanges traduciendo la violación del índice único (carrera entre dos peticiones) a 409.</summary>
    private async Task GuardarAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 })
        {
            throw ApiException.Conflict("Ya existe una imputación para ese proyecto y día.");
        }
    }

    private static bool Iguales(double a, double b) => Math.Abs(a - b) < 1e-9;

    private static DiaDto ToDia(Imputacion i) => new(i.Id, i.Fecha, i.HorasRectificadas, i.HorasImputadas, i.RectificadoEn is not null);

    internal static object Snapshot(Imputacion i) => new
    {
        i.Id, i.ProyectoId, i.UsuarioEmail, i.Fecha, i.HorasImputadas, i.HorasRectificadas, i.RectificadoPor,
    };
}
