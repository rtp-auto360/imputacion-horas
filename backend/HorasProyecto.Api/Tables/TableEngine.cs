using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Tables;

/// <summary>
/// Columna de una tabla de la UI. Value es el valor tipado (para ordenar y exportar);
/// el filtro de texto compara contra el valor formateado tal como se ve en pantalla.
/// </summary>
public sealed record TableColumn<T>(string Key, string Header, Func<T, object?> Value);

public sealed record TablePage<T>(int Total, int Filtered, int Offset, IReadOnlyList<T> Items);

/// <summary>
/// Parámetros comunes de todas las tablas:
/// <c>sort</c>, <c>dir</c> (asc|desc), <c>offset</c>, <c>limit</c> (100 por defecto),
/// <c>f.&lt;columna&gt;</c> (texto a buscar) y <c>format=xlsx</c> para exportar.
/// </summary>
public sealed class TableRequest
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 500;

    public string? Sort { get; init; }
    public bool Descending { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; } = DefaultLimit;
    public IReadOnlyDictionary<string, string> Filters { get; init; } = new Dictionary<string, string>();
    public bool Export { get; init; }

    public static TableRequest From(IQueryCollection query)
    {
        var filters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in query)
        {
            if (key.StartsWith("f.", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
            {
                filters[key[2..]] = value.ToString().Trim();
            }
        }

        return new TableRequest
        {
            Sort = query["sort"].ToString() is { Length: > 0 } s ? s : null,
            Descending = string.Equals(query["dir"], "desc", StringComparison.OrdinalIgnoreCase),
            Offset = int.TryParse(query["offset"], out var o) && o > 0 ? o : 0,
            Limit = int.TryParse(query["limit"], out var l) && l > 0 ? Math.Min(l, MaxLimit) : DefaultLimit,
            Filters = filters,
            Export = string.Equals(query["format"], "xlsx", StringComparison.OrdinalIgnoreCase),
        };
    }
}

public static class TableEngine
{
    private static readonly CultureInfo Es = new("es-ES");
    private static readonly StringComparer EsComparer = StringComparer.Create(Es, ignoreCase: true);

    /// <summary>
    /// Respuesta estándar de una tabla: JSON paginado o, con format=xlsx, el Excel completo
    /// (todas las filas filtradas y ordenadas, sin paginar).
    /// </summary>
    public static IActionResult Respond<T>(
        HttpRequest http,
        IEnumerable<T> rows,
        IReadOnlyList<TableColumn<T>> columns,
        string exportName)
    {
        var request = TableRequest.From(http.Query);
        var all = rows as IReadOnlyCollection<T> ?? rows.ToList();
        var filtered = Sort(Filter(all, columns, request), columns, request).ToList();

        if (request.Export)
        {
            var bytes = ToXlsx(filtered, columns, exportName);
            var fileName = $"{exportName}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
            return new FileContentResult(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
            {
                FileDownloadName = fileName,
            };
        }

        var page = filtered.Skip(request.Offset).Take(request.Limit).ToList();
        return new OkObjectResult(new TablePage<T>(all.Count, filtered.Count, request.Offset, page));
    }

    public static IEnumerable<T> Filter<T>(IEnumerable<T> rows, IReadOnlyList<TableColumn<T>> columns, TableRequest request)
    {
        var active = request.Filters
            .Select(f => (Column: columns.FirstOrDefault(c => string.Equals(c.Key, f.Key, StringComparison.OrdinalIgnoreCase)), Text: Normalize(f.Value)))
            .Where(f => f.Column is not null && f.Text.Length > 0)
            .ToList();

        return active.Count == 0
            ? rows
            : rows.Where(row => active.All(f => Normalize(Format(f.Column!.Value(row))).Contains(f.Text, StringComparison.Ordinal)));
    }

    public static IEnumerable<T> Sort<T>(IEnumerable<T> rows, IReadOnlyList<TableColumn<T>> columns, TableRequest request)
    {
        var column = columns.FirstOrDefault(c => string.Equals(c.Key, request.Sort, StringComparison.OrdinalIgnoreCase));
        if (column is null)
        {
            return rows;
        }

        var comparer = Comparer<object?>.Create(CompareValues);
        return request.Descending
            ? rows.OrderByDescending(column.Value, comparer)
            : rows.OrderBy(column.Value, comparer);
    }

    /// <summary>Texto tal como se muestra en la UI (formato español).</summary>
    public static string Format(object? value) => value switch
    {
        null => "",
        string s => s,
        bool b => b ? "Sí" : "No",
        DateOnly d => d.ToString("dd/MM/yyyy", Es),
        DateTime dt => dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Es),
        double n => n.ToString("0.##", Es),
        decimal n => n.ToString("0.##", Es),
        IFormattable f => f.ToString(null, Es),
        _ => value.ToString() ?? "",
    };

    private static int CompareValues(object? a, object? b)
    {
        if (a is null) return b is null ? 0 : -1;
        if (b is null) return 1;
        if (a is string sa && b is string sb) return EsComparer.Compare(sa, sb);
        if (a is IComparable ca && a.GetType() == b.GetType()) return ca.CompareTo(b);
        return EsComparer.Compare(Format(a), Format(b));
    }

    /// <summary>Minúsculas y sin tildes, para que "jose" encuentre "José".</summary>
    private static string Normalize(string text)
    {
        var decomposed = text.ToLower(Es).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static byte[] ToXlsx<T>(IReadOnlyList<T> rows, IReadOnlyList<TableColumn<T>> columns, string sheetName)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SafeSheetName(sheetName));

        for (var c = 0; c < columns.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = columns[c].Header;
        }
        sheet.Row(1).Style.Font.Bold = true;

        for (var r = 0; r < rows.Count; r++)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = sheet.Cell(r + 2, c + 1);
                switch (columns[c].Value(rows[r]))
                {
                    case null:
                        break;
                    case DateOnly d:
                        cell.Value = d.ToDateTime(TimeOnly.MinValue);
                        cell.Style.DateFormat.Format = "dd/mm/yyyy";
                        break;
                    case DateTime dt:
                        cell.Value = dt.ToLocalTime();
                        cell.Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
                        break;
                    case double n:
                        cell.Value = n;
                        break;
                    case int n:
                        cell.Value = n;
                        break;
                    case long n:
                        cell.Value = n;
                        break;
                    case decimal n:
                        cell.Value = n;
                        break;
                    case bool b:
                        cell.Value = b ? "Sí" : "No";
                        break;
                    case var other:
                        cell.Value = Format(other);
                        break;
                }
            }
        }

        if (columns.Count > 0)
        {
            sheet.Range(1, 1, Math.Max(rows.Count + 1, 1), columns.Count).SetAutoFilter();
            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 500));
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string SafeSheetName(string name)
    {
        var invalid = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var clean = new string(name.Where(ch => !invalid.Contains(ch)).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? "Datos" : clean[..Math.Min(clean.Length, 31)];
    }
}
