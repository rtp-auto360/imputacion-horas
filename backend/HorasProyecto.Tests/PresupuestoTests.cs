using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class PresupuestoTests
{
    private static async Task<JsonElement> General(TestApp app, int id)
    {
        var page = await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200);
        return page.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);
    }

    [Fact]
    public async Task Por_defecto_es_cero()
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("G1", Hoy);
        Assert.Equal(0, (await General(app, id)).GetProperty("presupuesto").GetDouble());
    }

    [Fact]
    public async Task Se_guarda_al_crear_y_al_modificar()
    {
        using var app = new TestApp();
        var admin = app.As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, presupuesto = 120.5 });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();
        Assert.Equal(120.5, (await General(app, id)).GetProperty("presupuesto").GetDouble());

        await Expect(await admin.PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, presupuesto = 300 }), 204);
        Assert.Equal(300, (await General(app, id)).GetProperty("presupuesto").GetDouble());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2_000_000)]
    public async Task Rechaza_valores_negativos_o_desorbitados(double presupuesto)
    {
        using var app = new TestApp();
        var r = await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, presupuesto });
        await Expect(r, 400);
    }

    [Fact]
    public async Task En_personales_se_ignora_y_queda_a_cero()
    {
        using var app = new TestApp();
        await Expect(await app.As(Usuario).PostAsJsonAsync("/api/proyectos", new { nombre = "Mío", presupuesto = 50 }), 201);
        var page = await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/personales"), 200);
        Assert.Equal(0, page.GetProperty("items")[0].GetProperty("presupuesto").GetDouble());
    }

    [Fact]
    public async Task Reimportar_desde_Excel_no_pisa_el_presupuesto()
    {
        using var app = new TestApp();
        var admin = app.As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "P1", nombre = "Viejo", fechaDesde = new DateOnly(2026, 1, 1), fechaHasta = new DateOnly(2026, 12, 31), presupuesto = 80 });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("datos");
        string[] cab = ["codigo_proyecto", "proyecto", "fase", "fecha_inicio", "fecha_fin", "cliente", "usuario"];
        for (var c = 0; c < cab.Length; c++) ws.Cell(1, c + 1).Value = cab[c];
        ws.Cell(2, 1).Value = "P1";
        ws.Cell(2, 2).Value = "Nuevo nombre";
        ws.Cell(2, 4).Value = new DateTime(2026, 1, 1);
        ws.Cell(2, 5).Value = new DateTime(2026, 12, 31);
        ws.Cell(2, 7).Value = Usuario;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(ms.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "archivo", "datos.xlsx");
        await Expect(await admin.PostAsync("/api/admin/importacion/proyectos?aplicar=true", content), 200);

        var p = await General(app, id);
        Assert.Equal("Nuevo nombre", p.GetProperty("nombre").GetString());
        Assert.Equal(80, p.GetProperty("presupuesto").GetDouble());
    }
}
