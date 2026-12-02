using System.Net.Http.Json;
using ClosedXML.Excel;
using HorasProyecto.Api.Exportacion;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class ReporteSemanalTests
{
    private static readonly DateOnly LunesAnterior = new(2026, 11, 23);

    private static async Task<(HttpResponseMessage Response, XLWorkbook Libro)> Descargar(TestApp app, string email, string query, string? impersonate = null)
    {
        var r = await app.As(email, impersonate).GetAsync($"/api/imputaciones/reporte-semanal?{query}");
        await Expect(r, 200);
        var libro = new XLWorkbook(new MemoryStream(await r.Content.ReadAsByteArrayAsync()));
        return (r, libro);
    }

    private static async Task<int> Proyecto(TestApp app, string nombre, string? cliente)
    {
        var r = await app.As(Usuario).PostAsJsonAsync("/api/proyectos", new { nombre, cliente });
        await Expect(r, 201);
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Genera_el_formato_de_Berocam_con_los_proyectos_y_el_total()
    {
        using var app = new TestApp();
        var molins = await Proyecto(app, "CACE Producción", "Molins");
        var interno = await Proyecto(app, "Z120 - Interno Data", null);
        await Proyecto(app, "Mantenimiento", "Momentum"); // 0 h
        await app.ImputarAsync(Usuario, molins, LunesAnterior, 2);
        await app.ImputarAsync(Usuario, molins, LunesAnterior.AddDays(1), 1.5);
        await app.ImputarAsync(Usuario, interno, LunesAnterior.AddDays(4), 8);

        var (r, libro) = await Descargar(app, Usuario, $"fecha={LunesAnterior.AddDays(2):yyyy-MM-dd}");
        Assert.Equal("20261127-usuario-Fichero reporte horas.xlsx", r.Content.Headers.ContentDisposition?.FileNameStar);

        var ws = libro.Worksheet("Horas semanales");
        Assert.Equal("Reporte de horas semanales", ws.Cell("C5").GetString());
        Assert.Equal(["Mes", "Semana", "Cliente + Proyecto", "Cantidad de horas"],
            new[] { "C6", "D6", "E6", "F6" }.Select(c => ws.Cell(c).GetString()));
        Assert.Equal("Noviembre", ws.Cell("C8").GetString());
        Assert.Equal("Del 23 al 27 de noviembre\nde 2026", ws.Cell("D8").GetString());

        // Con horas primero; el de 0 h también aparece (no se pidió soloConHoras).
        Assert.Equal("Molins. CACE Producción", ws.Cell("E8").GetString());
        Assert.Equal(3.5, ws.Cell("F8").GetDouble());
        Assert.Equal("Z120 - Interno Data", ws.Cell("E9").GetString());
        Assert.Equal("Momentum. Mantenimiento", ws.Cell("E10").GetString());
        Assert.Equal(0, ws.Cell("F10").GetDouble());

        // Mínimo 10 filas de datos (8..17) y TOTAL en la 18 con SUM.
        Assert.Equal("TOTAL", ws.Cell("C18").GetString());
        Assert.Equal("SUM(F8:F17)", ws.Cell("F18").FormulaA1);
        Assert.Equal(11.5, ws.Cell("F18").CachedValue.GetNumber()); // valor guardado para vistas previas
        Assert.Contains(ws.MergedRanges, m => m.RangeAddress.ToString() == "C8:C17");
        Assert.Contains(ws.MergedRanges, m => m.RangeAddress.ToString() == "D8:D17");
        Assert.Contains(ws.MergedRanges, m => m.RangeAddress.ToString() == "C18:E18");
        Assert.Contains(ws.MergedRanges, m => m.RangeAddress.ToString() == "C5:F5");
        Assert.Single(ws.Pictures); // logo
        Assert.False(ws.ShowGridLines);
    }

    [Fact]
    public async Task Solo_con_horas_omite_los_proyectos_a_cero()
    {
        using var app = new TestApp();
        var p = await Proyecto(app, "Con horas", null);
        await Proyecto(app, "Sin horas", null);
        await app.ImputarAsync(Usuario, p, LunesAnterior, 4);

        var (_, libro) = await Descargar(app, Usuario, $"fecha={LunesAnterior:yyyy-MM-dd}&soloConHoras=true");
        var ws = libro.Worksheet(1);
        Assert.Equal("Con horas", ws.Cell("E8").GetString());
        Assert.True(ws.Cell("E9").IsEmpty());
    }

    [Fact]
    public async Task Mas_de_diez_proyectos_amplian_la_tabla()
    {
        using var app = new TestApp();
        for (var i = 1; i <= 12; i++) await Proyecto(app, $"Proyecto {i:00}", null);

        var (_, libro) = await Descargar(app, Usuario, $"fecha={LunesAnterior:yyyy-MM-dd}");
        var ws = libro.Worksheet(1);
        Assert.Equal("TOTAL", ws.Cell("C20").GetString());
        Assert.Equal("SUM(F8:F19)", ws.Cell("F20").FormulaA1);
    }

    [Fact]
    public async Task Admin_impersonando_exporta_la_semana_del_usuario()
    {
        using var app = new TestApp();
        var p = await Proyecto(app, "Del usuario", null);
        await app.ImputarAsync(Usuario, p, LunesAnterior, 6);

        var (r, libro) = await Descargar(app, Admin, $"fecha={LunesAnterior:yyyy-MM-dd}", impersonate: Usuario);
        Assert.StartsWith("20261127-usuario-", r.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(6, libro.Worksheet(1).Cell("F8").GetDouble());
    }

    [Theory]
    [InlineData("2026-11-02", "2026-11-06", "Del 2 al 6 de noviembre\nde 2026", "Noviembre")]
    [InlineData("2026-11-30", "2026-12-04", "Del 30 de noviembre al 4 de diciembre\nde 2026", "Noviembre / Diciembre")]
    [InlineData("2026-12-28", "2027-01-01", "Del 28 de diciembre de 2026\nal 1 de enero de 2027", "Diciembre / Enero")]
    public void Textos_de_semana_y_mes(string desde, string hasta, string semana, string mes)
    {
        Assert.Equal(semana, ReporteSemanalService.TextoSemana(DateOnly.Parse(desde), DateOnly.Parse(hasta)));
        Assert.Equal(mes, ReporteSemanalService.TextoMes(DateOnly.Parse(desde), DateOnly.Parse(hasta)));
    }
}
