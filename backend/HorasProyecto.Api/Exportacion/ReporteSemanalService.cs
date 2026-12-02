using ClosedXML.Excel;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Imputaciones;

namespace HorasProyecto.Api.Exportacion;

public sealed record ArchivoExcel(string Nombre, byte[] Contenido);

/// <summary>
/// "Fichero reporte horas" de Berocam: una semana del usuario efectivo con el formato exacto del
/// Excel de ejemplo (logo, título azul, Mes | Semana | Cliente + Proyecto | Cantidad de horas, TOTAL con SUM).
/// Las horas son las vigentes (rectificadas).
/// </summary>
public sealed class ReporteSemanalService(ImputacionesService imputaciones, CurrentUser user)
{
    private const int FilasMinimas = 10;
    private const int PrimeraFila = 8;

    private const string FuenteLigera = "Source Sans Pro Light";
    private const string FuenteTitulo = "Source Sans Pro SemiBold";
    private static readonly XLColor Azul = XLColor.FromHtml("#0081FF");

    public async Task<ArchivoExcel> GenerarAsync(DateOnly diaDeLaSemana, bool soloConHoras, CancellationToken ct)
    {
        var lunes = Calendario.InicioSemana(diaDeLaSemana);
        var domingo = lunes.AddDays(6);
        var resumen = await imputaciones.ResumenAsync(lunes, domingo, ct);

        var proyectos = resumen.Proyectos.Where(p => !soloConHoras || p.Horas > 0).ToList();
        var filas = Etiquetas(proyectos);

        // Lunes a viernes; si hay horas en fin de semana, hasta el último día con horas.
        var ultimoConHoras = resumen.TotalesDia.Where(t => t.Horas > 0).Select(t => t.Fecha).DefaultIfEmpty(lunes).Max();
        var fin = ultimoConHoras > lunes.AddDays(4) ? ultimoConHoras : lunes.AddDays(4);

        var contenido = Construir(filas, TextoMes(lunes, fin), TextoSemana(lunes, fin));
        var prefijo = user.Email.Split('@')[0];
        var nombre = $"{lunes.AddDays(4):yyyyMMdd}-{prefijo}-Fichero reporte horas.xlsx";
        return new ArchivoExcel(nombre, contenido);
    }

    /// <summary>"Cliente. Proyecto" (sin cliente, solo el nombre). Si dos filas coinciden, se distinguen por la fase o el código.</summary>
    private static List<(string Texto, double Horas)> Etiquetas(List<ProyectoPeriodoDto> proyectos)
    {
        string Base(ProyectoPeriodoDto p) => string.IsNullOrWhiteSpace(p.Cliente) ? p.Nombre : $"{p.Cliente}. {p.Nombre}";
        var repetidas = proyectos.GroupBy(Base).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return proyectos
            .Select(p =>
            {
                var texto = Base(p);
                if (repetidas.Contains(texto))
                {
                    texto += $" ({p.Fase ?? p.Codigo ?? p.ProyectoId.ToString()})";
                }
                return (texto, p.Horas);
            })
            .OrderByDescending(f => f.Horas > 0)
            .ThenBy(f => f.texto, StringComparer.Create(Calendario.Es, true))
            .ToList();
    }

    private static string Mes(DateOnly d) => Calendario.Es.DateTimeFormat.GetMonthName(d.Month);

    private static string Capitalizar(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Calendario.Es) + s[1..];

    public static string TextoMes(DateOnly desde, DateOnly hasta) =>
        desde.Month == hasta.Month ? Capitalizar(Mes(desde)) : $"{Capitalizar(Mes(desde))} / {Capitalizar(Mes(hasta))}";

    /// <summary>"Del 2 al 6 de noviembre\nde 2026" (como el ejemplo), con variantes si cruza mes o año.</summary>
    public static string TextoSemana(DateOnly desde, DateOnly hasta)
    {
        if (desde.Year != hasta.Year)
        {
            return $"Del {desde.Day} de {Mes(desde)} de {desde.Year}\nal {hasta.Day} de {Mes(hasta)} de {hasta.Year}";
        }
        return desde.Month == hasta.Month
            ? $"Del {desde.Day} al {hasta.Day} de {Mes(hasta)}\nde {hasta.Year}"
            : $"Del {desde.Day} de {Mes(desde)} al {hasta.Day} de {Mes(hasta)}\nde {hasta.Year}";
    }

    private static byte[] Construir(List<(string Texto, double Horas)> filas, string mes, string semana)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Horas semanales");
        ws.ShowGridLines = false;
        ws.SheetView.ZoomScale = 130;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        ws.Style.Font.FontName = FuenteLigera;

        // Anchos y altos del ejemplo.
        double[] anchos = [11.54, 3.82, 11.54, 19.82, 41.54, 18.18, 25.54];
        for (var c = 0; c < anchos.Length; c++) ws.Column(c + 1).Width = anchos[c];
        for (var r = 1; r <= 4; r++) ws.Row(r).Height = 7.75;
        ws.Row(5).Height = 43.4;
        ws.Row(6).Height = 34.4;

        var nFilas = Math.Max(FilasMinimas, filas.Count);
        var ultimaDatos = PrimeraFila + nFilas - 1;
        var filaTotal = ultimaDatos + 1;
        for (var r = 7; r <= filaTotal; r++) ws.Row(r).Height = 22.4;

        // Logo (A1 → D5, como en el ejemplo).
        using (var logo = typeof(ReporteSemanalService).Assembly.GetManifestResourceStream("logo-berocam.jpeg"))
        {
            if (logo is not null)
            {
                ws.AddPicture(logo).MoveTo(ws.Cell("A1"), 11, 9).WithSize(195, 62);
            }
        }

        // Título.
        var titulo = ws.Range("C5:F5").Merge();
        titulo.Value = "Reporte de horas semanales";
        titulo.Style.Font.SetFontName(FuenteTitulo).Font.SetFontSize(16).Font.SetBold().Font.SetFontColor(Azul);
        Centrar(titulo.Style, wrap: true);

        // Cabecera (filas 6-7 combinadas por columna).
        string[] cabeceras = ["Mes", "Semana", "Cliente + Proyecto", "Cantidad de horas"];
        for (var i = 0; i < cabeceras.Length; i++)
        {
            var col = (char)('C' + i);
            var r = ws.Range($"{col}6:{col}7").Merge();
            r.Value = cabeceras[i];
            r.Style.Font.SetFontSize(12).Font.SetBold();
            Centrar(r.Style, wrap: true);
            Bordes(r);
        }

        // Mes y semana combinados a lo largo de todas las filas de datos.
        var celdaMes = ws.Range($"C{PrimeraFila}:C{ultimaDatos}").Merge();
        celdaMes.Value = mes;
        var celdaSemana = ws.Range($"D{PrimeraFila}:D{ultimaDatos}").Merge();
        celdaSemana.Value = semana;
        foreach (var r in new[] { celdaMes, celdaSemana })
        {
            r.Style.Font.SetFontSize(12);
            Centrar(r.Style, wrap: true);
            Bordes(r);
        }

        for (var i = 0; i < nFilas; i++)
        {
            var fila = PrimeraFila + i;
            var proyecto = ws.Cell(fila, 5);
            var horas = ws.Cell(fila, 6);
            if (i < filas.Count)
            {
                proyecto.Value = filas[i].Texto;
                horas.Value = filas[i].Horas;
            }
            foreach (var c in new[] { proyecto, horas })
            {
                c.Style.Font.SetFontSize(12);
                Centrar(c.Style, wrap: c == proyecto);
                Bordes(c.AsRange());
            }
        }

        // TOTAL.
        var total = ws.Range($"C{filaTotal}:E{filaTotal}").Merge();
        total.Value = "TOTAL";
        total.Style.Font.SetFontSize(12).Font.SetBold();
        Centrar(total.Style, wrap: true);
        Bordes(total);
        var suma = ws.Cell(filaTotal, 6);
        suma.FormulaA1 = $"SUM(F{PrimeraFila}:F{ultimaDatos})";
        suma.Style.Font.SetFontSize(12);
        suma.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right).Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        Bordes(suma.AsRange());

        ws.PageSetup.PrintAreas.Add($"A1:G{filaTotal}");
        ws.SetTabSelected();
        // Guarda el resultado del SUM (las vistas previas de Outlook, Teams o el explorador no recalculan)
        // y pide a Excel que recalcule al abrir.
        wb.FullCalculationOnLoad = true;

        using var ms = new MemoryStream();
        wb.SaveAs(ms, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        return ms.ToArray();
    }

    private static void Centrar(IXLStyle s, bool wrap)
    {
        s.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
            .Alignment.SetVertical(XLAlignmentVerticalValues.Center)
            .Alignment.SetWrapText(wrap);
    }

    private static void Bordes(IXLRange r)
    {
        r.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(XLColor.Black);
    }
}
