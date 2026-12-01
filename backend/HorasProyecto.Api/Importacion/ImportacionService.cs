using System.Globalization;
using ClosedXML.Excel;
using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Intranet;
using HorasProyecto.Api.Proyectos;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Importacion;

public enum AccionImportacion
{
    Crear,
    Actualizar,
    SinCambios,
}

public sealed record ProyectoImportado(
    string Codigo, string Nombre, string? Fase, string? Cliente, DateOnly FechaDesde, DateOnly? FechaHasta,
    string Accion, List<string> Cambios, List<string> UsuariosNuevos, List<string> UsuariosYaAsignados, int? ProyectoId);

public sealed record ResultadoImportacion(
    bool Aplicado,
    int Filas,
    int FilasVacias,
    int FilasRepetidas,
    int Crear,
    int Actualizar,
    int SinCambios,
    int AsignacionesNuevas,
    List<ProyectoImportado> Proyectos,
    List<string> Avisos,
    List<string> Errores);

/// <summary>
/// Importación de proyectos generales y sus asignaciones desde Excel (formato de datos.xlsx):
/// columnas codigo_proyecto, proyecto, fase, fecha_inicio, fecha_fin, cliente, usuario (nombre_usuario se ignora).
/// Cada código + fase es un proyecto. Es idempotente: crea lo que falta, actualiza nombre/cliente/fechas
/// y añade asignaciones; nunca borra proyectos ni quita asignaciones. Con errores no se aplica nada.
/// </summary>
public sealed class ImportacionService(
    HorasDbContext db, ProyectosService proyectos, IntranetDirectory directory, CurrentUser user, AuditService audit)
{
    public const long MaxBytes = 5 * 1024 * 1024;

    private static readonly string[] Requeridas = ["codigo_proyecto", "proyecto", "fecha_inicio", "usuario"];

    private sealed record Fila(int Numero, string Codigo, string Nombre, string? Fase, string? Cliente, DateOnly Desde, DateOnly? Hasta, string Email);

    public async Task<ResultadoImportacion> ImportarAsync(Stream excel, bool aplicar, CancellationToken ct)
    {
        var avisos = new List<string>();
        var errores = new List<string>();
        var (filas, total, vacias) = Leer(excel, errores);

        // Filas idénticas (mismo código, fase y usuario con los mismos datos) se cuentan una vez.
        var unicas = filas.DistinctBy(f => (f.Codigo, f.Fase ?? "", f.Email, f.Nombre, f.Cliente, f.Desde, f.Hasta)).ToList();
        var repetidas = filas.Count - unicas.Count;

        var grupos = unicas.GroupBy(f => (f.Codigo, Fase: f.Fase ?? "")).OrderBy(g => g.Key.Codigo).ThenBy(g => g.Key.Fase).ToList();
        var resultado = new List<ProyectoImportado>();
        var cambiosPendientes = new List<(Proyecto Proyecto, bool Nuevo, object? Antes, List<IntranetUser> Altas)>();

        var existentes = await db.Proyectos.Include(p => p.Asignaciones)
            .Where(p => p.Tipo == TipoProyecto.General)
            .ToListAsync(ct);
        var usuarios = new Dictionary<string, IntranetUser?>();
        // Usuarios que no se pueden asignar → proyectos afectados (un aviso por usuario, no por fila).
        var noExisten = new SortedDictionary<string, List<string>>();
        var inactivos = new SortedDictionary<string, List<string>>();
        var sinRol = new SortedDictionary<string, List<string>>();

        foreach (var g in grupos)
        {
            var primera = g.First();
            var distintos = g.Select(f => (f.Nombre, f.Cliente, f.Desde, f.Hasta)).Distinct().ToList();
            if (distintos.Count > 1)
            {
                errores.Add($"Filas {string.Join(", ", g.Select(f => f.Numero))}: el proyecto {Etiqueta(primera)} tiene nombre, cliente o fechas distintos entre filas.");
                continue;
            }

            var request = new ProyectoRequest(primera.Codigo, primera.Nombre, primera.Cliente, primera.Fase, null, primera.Desde, primera.Hasta);
            var existente = existentes.FirstOrDefault(p => p.Codigo == primera.Codigo && (p.Fase ?? "") == (primera.Fase ?? ""));
            var proyecto = existente ?? new Proyecto { Tipo = TipoProyecto.General, CreadoPor = user.RealEmail, CreadoEn = DateTime.UtcNow };
            var antes = existente is null ? null : ProyectosService.Snapshot(existente);
            var cambios = existente is null ? [] : Diferencias(existente, request);

            try
            {
                var descripcion = proyecto.Descripcion; // la importación no toca la descripción
                ProyectosService.Aplicar(proyecto, request with { Descripcion = descripcion });
                if (existente is not null && cambios.Count > 0)
                {
                    await proyectos.ComprobarRangoAsync(proyecto, ct);
                }
            }
            catch (ApiException ex)
            {
                errores.Add($"Filas {string.Join(", ", g.Select(f => f.Numero))} ({Etiqueta(primera)}): {ex.Message}");
                if (existente is not null)
                {
                    await db.Entry(existente).ReloadAsync(ct); // deshacer lo aplicado en memoria
                }
                continue;
            }

            // Usuarios: deben existir en la Intranet y tener acceso; si no, aviso y no se asignan.
            var altas = new List<IntranetUser>();
            var yaAsignados = new List<string>();
            foreach (var fila in g.DistinctBy(f => f.Email))
            {
                if (!usuarios.TryGetValue(fila.Email, out var u))
                {
                    u = await directory.FindUserAsync(fila.Email, ct);
                    usuarios[fila.Email] = u;
                }
                if (u is null)
                {
                    Anotar(noExisten, fila.Email, Etiqueta(fila));
                }
                else if (!u.Activo)
                {
                    Anotar(inactivos, fila.Email, Etiqueta(fila));
                }
                else if (u.Rol is null)
                {
                    Anotar(sinRol, fila.Email, Etiqueta(fila));
                }
                else if (existente?.Asignaciones.Any(a => a.UsuarioEmail == u.Email) == true)
                {
                    yaAsignados.Add(u.Email);
                }
                else
                {
                    altas.Add(u);
                }
            }

            var accion = existente is null ? AccionImportacion.Crear : cambios.Count > 0 ? AccionImportacion.Actualizar : AccionImportacion.SinCambios;
            resultado.Add(new ProyectoImportado(primera.Codigo, primera.Nombre, primera.Fase, primera.Cliente, primera.Desde, primera.Hasta,
                accion.ToString(), cambios, altas.Select(a => a.Email).ToList(), yaAsignados, existente?.Id));
            if (accion != AccionImportacion.SinCambios || altas.Count > 0)
            {
                cambiosPendientes.Add((proyecto, existente is null, antes, altas));
            }
        }

        foreach (var (email, lista) in noExisten)
        {
            avisos.Add($"{email} no existe en la Intranet; no se asigna a: {string.Join(", ", lista)}.");
        }
        foreach (var (email, lista) in inactivos)
        {
            avisos.Add($"{email} está inactivo en la Intranet; no se asigna a: {string.Join(", ", lista)}. Actívalo y vuelve a importar.");
        }
        foreach (var (email, lista) in sinRol)
        {
            avisos.Add($"{email} no tiene rol imputacion-horas en la Intranet; no se asigna a: {string.Join(", ", lista)}. Asígnale el rol y vuelve a importar.");
        }

        var r = new ResultadoImportacion(
            Aplicado: false,
            Filas: total,
            FilasVacias: vacias,
            FilasRepetidas: repetidas,
            Crear: resultado.Count(p => p.Accion == nameof(AccionImportacion.Crear)),
            Actualizar: resultado.Count(p => p.Accion == nameof(AccionImportacion.Actualizar)),
            SinCambios: resultado.Count(p => p.Accion == nameof(AccionImportacion.SinCambios)),
            AsignacionesNuevas: resultado.Sum(p => p.UsuariosNuevos.Count),
            Proyectos: resultado,
            Avisos: avisos,
            Errores: errores);

        if (!aplicar || errores.Count > 0)
        {
            db.ChangeTracker.Clear(); // simulación o errores: no se guarda nada
            if (aplicar)
            {
                throw ApiException.BadRequest($"El archivo tiene {errores.Count} error(es); no se ha importado nada. Corrígelos y vuelve a intentarlo.");
            }
            return r;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var (proyecto, nuevo, _, _) in cambiosPendientes.Where(c => c.Nuevo))
        {
            db.Proyectos.Add(proyecto);
        }
        foreach (var (proyecto, nuevo, _, _) in cambiosPendientes.Where(c => !c.Nuevo))
        {
            proyecto.ModificadoPor = user.RealEmail;
            proyecto.ModificadoEn = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct); // ids de los proyectos nuevos

        foreach (var (proyecto, nuevo, antes, altas) in cambiosPendientes)
        {
            foreach (var u in altas)
            {
                db.ProyectoUsuarios.Add(new ProyectoUsuario
                {
                    ProyectoId = proyecto.Id,
                    UsuarioEmail = u.Email,
                    UsuarioNombre = u.Nombre,
                    AsignadoPor = user.RealEmail,
                    AsignadoEn = DateTime.UtcNow,
                });
            }
            audit.Add("proyecto", proyecto.Id, nuevo ? "importar-crear" : "importar", antes,
                new { Proyecto = ProyectosService.Snapshot(proyecto), Asignados = altas.Select(a => a.Email) });
        }
        audit.Add("importacion", null, "proyectos-generales", null,
            new { r.Filas, r.Crear, r.Actualizar, r.SinCambios, r.AsignacionesNuevas, Avisos = avisos.Count });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return r with { Aplicado = true };
    }

    private static List<string> Diferencias(Proyecto p, ProyectoRequest r)
    {
        var cambios = new List<string>();
        if (p.Nombre != r.Nombre?.Trim()) cambios.Add($"Nombre: {p.Nombre} → {r.Nombre}");
        if ((p.Cliente ?? "") != (r.Cliente?.Trim() ?? "")) cambios.Add($"Cliente: {p.Cliente ?? "—"} → {r.Cliente ?? "—"}");
        if (p.FechaDesde != r.FechaDesde) cambios.Add($"Desde: {Fecha(p.FechaDesde)} → {Fecha(r.FechaDesde)}");
        if (p.FechaHasta != r.FechaHasta) cambios.Add($"Hasta: {Fecha(p.FechaHasta)} → {Fecha(r.FechaHasta)}");
        return cambios;
    }

    private static void Anotar(SortedDictionary<string, List<string>> mapa, string email, string proyecto)
    {
        if (!mapa.TryGetValue(email, out var lista))
        {
            mapa[email] = lista = [];
        }
        if (!lista.Contains(proyecto))
        {
            lista.Add(proyecto);
        }
    }

    private static string Fecha(DateOnly? d) => d is { } v ? Calendario.Texto(v) : "sin fin";

    private static string Etiqueta(Fila f) => f.Fase is null ? f.Codigo : $"{f.Codigo} ({f.Fase})";

    /// <summary>Lee la primera hoja. Las columnas se localizan por el nombre de la cabecera (fila 1).</summary>
    private static (List<Fila> Filas, int Total, int Vacias) Leer(Stream excel, List<string> errores)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(excel);
        }
        catch (Exception)
        {
            throw ApiException.BadRequest("El archivo no es un Excel (.xlsx) válido.");
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.First();
            var used = sheet.RangeUsed();
            if (used is null)
            {
                throw ApiException.BadRequest("El Excel está vacío.");
            }

            var cabecera = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in sheet.Row(1).CellsUsed())
            {
                cabecera[cell.GetString().Trim()] = cell.Address.ColumnNumber;
            }
            var faltan = Requeridas.Where(c => !cabecera.ContainsKey(c)).ToList();
            if (faltan.Count > 0)
            {
                throw ApiException.BadRequest(
                    $"Faltan columnas en la primera fila: {string.Join(", ", faltan)}. Columnas esperadas: codigo_proyecto, proyecto, fase, fecha_inicio, fecha_fin, cliente, usuario.");
            }

            var filas = new List<Fila>();
            int total = 0, vacias = 0;
            for (var n = 2; n <= used.LastRow().RowNumber(); n++)
            {
                var row = sheet.Row(n);
                string Texto(string col) => cabecera.TryGetValue(col, out var c) ? row.Cell(c).GetString().Trim() : "";
                total++;

                if (Requeridas.All(c => Texto(c) == "") && Texto("fase") == "" && Texto("cliente") == "")
                {
                    vacias++;
                    continue;
                }

                var problemas = new List<string>();
                var codigo = Texto("codigo_proyecto").ToUpperInvariant();
                var nombre = Texto("proyecto");
                var email = Texto("usuario").ToLowerInvariant();
                if (codigo == "") problemas.Add("falta el código");
                if (nombre == "") problemas.Add("falta el nombre del proyecto");
                if (email == "") problemas.Add("falta el usuario");
                var desde = LeerFecha(row, cabecera, "fecha_inicio", problemas, obligatoria: true);
                var hasta = LeerFecha(row, cabecera, "fecha_fin", problemas, obligatoria: false);

                if (problemas.Count > 0)
                {
                    errores.Add($"Fila {n}: {string.Join("; ", problemas)}.");
                    continue;
                }

                filas.Add(new Fila(n, codigo, nombre, NullSiVacio(Texto("fase")), NullSiVacio(Texto("cliente")), desde!.Value, hasta, email));
            }

            return (filas, total, vacias);
        }
    }

    private static DateOnly? LeerFecha(IXLRow row, Dictionary<string, int> cabecera, string col, List<string> problemas, bool obligatoria)
    {
        if (!cabecera.TryGetValue(col, out var c) || row.Cell(c).IsEmpty())
        {
            if (obligatoria) problemas.Add($"falta {col}");
            return null;
        }

        var cell = row.Cell(c);
        if (cell.DataType == XLDataType.DateTime)
        {
            return DateOnly.FromDateTime(cell.GetDateTime());
        }
        if (cell.DataType == XLDataType.Number)
        {
            return DateOnly.FromDateTime(DateTime.FromOADate(cell.GetDouble()));
        }

        var texto = cell.GetString().Trim();
        string[] formatos = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"];
        if (DateOnly.TryParseExact(texto, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            return d;
        }
        problemas.Add($"{col} no es una fecha válida ({texto})");
        return null;
    }

    private static string? NullSiVacio(string s) => s == "" ? null : s;
}
