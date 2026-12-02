using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using HorasProyecto.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class TipoPresupuestoTests
{
    private static async Task<JsonElement> Fila(TestApp app, string ruta, int id) =>
        (await Expect(await app.As(Admin).GetAsync(ruta), 200))
            .GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);

    private static Task<HttpResponseMessage> Crear(TestApp app, string? tipoPresupuesto) =>
        app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, tipoPresupuesto });

    [Fact]
    public async Task Por_defecto_es_C()
    {
        using var app = new TestApp();
        var id = (await Expect(await Crear(app, null), 201)).GetProperty("id").GetInt32();
        Assert.Equal("C", (await Fila(app, "/api/admin/proyectos/generales", id)).GetProperty("tipoPresupuesto").GetString());
    }

    [Theory]
    [InlineData("A")]
    [InlineData("s")] // se normaliza a mayúsculas
    [InlineData("M")]
    public async Task Se_guarda_y_se_modifica(string tipo)
    {
        using var app = new TestApp();
        var id = (await Expect(await Crear(app, "C"), 201)).GetProperty("id").GetInt32();
        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, tipoPresupuesto = tipo }), 204);
        Assert.Equal(tipo.ToUpperInvariant(), (await Fila(app, "/api/admin/proyectos/generales", id)).GetProperty("tipoPresupuesto").GetString());
    }

    [Theory]
    [InlineData("X")]
    [InlineData("CA")]
    public async Task Rechaza_tipos_no_validos(string tipo)
    {
        using var app = new TestApp();
        await Expect(await Crear(app, tipo), 400);
    }

    [Fact]
    public async Task Modificar_sin_enviarlo_lo_conserva()
    {
        using var app = new TestApp();
        var id = (await Expect(await Crear(app, "A"), 201)).GetProperty("id").GetInt32();
        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}", new { codigo = "G1", nombre = "Y", fechaDesde = Hoy }), 204);
        Assert.Equal("A", (await Fila(app, "/api/admin/proyectos/generales", id)).GetProperty("tipoPresupuesto").GetString());
    }

    [Fact]
    public async Task Los_personales_no_tienen_tipo()
    {
        using var app = new TestApp();
        await Expect(await app.As(Usuario).PostAsJsonAsync("/api/proyectos", new { nombre = "Mío", tipoPresupuesto = "A" }), 201);
        var p = (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/personales"), 200)).GetProperty("items")[0];
        Assert.Equal(JsonValueKind.Null, p.GetProperty("tipoPresupuesto").ValueKind);
    }

    [Fact]
    public async Task La_importacion_crea_con_C_y_no_cambia_el_existente()
    {
        using var app = new TestApp();
        var id = (await Expect(await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "P1", nombre = "Uno", fechaDesde = new DateOnly(2026, 1, 1), tipoPresupuesto = "M" }), 201)).GetProperty("id").GetInt32();

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("datos");
        string[] cab = ["codigo_proyecto", "proyecto", "fase", "fecha_inicio", "fecha_fin", "cliente", "usuario"];
        for (var c = 0; c < cab.Length; c++) ws.Cell(1, c + 1).Value = cab[c];
        object[][] filas = [["P1", "Uno renombrado"], ["P2", "Nuevo"]];
        for (var r = 0; r < filas.Length; r++)
        {
            ws.Cell(r + 2, 1).Value = (string)filas[r][0];
            ws.Cell(r + 2, 2).Value = (string)filas[r][1];
            ws.Cell(r + 2, 4).Value = new DateTime(2026, 1, 1);
            ws.Cell(r + 2, 7).Value = Usuario;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(ms.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "archivo", "datos.xlsx");
        await Expect(await app.As(Admin).PostAsync("/api/admin/importacion/proyectos?aplicar=true", content), 200);

        var items = (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200)).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("M", items.Single(p => p.GetProperty("id").GetInt32() == id).GetProperty("tipoPresupuesto").GetString());
        Assert.Equal("C", items.Single(p => p.GetProperty("codigo").GetString() == "P2").GetProperty("tipoPresupuesto").GetString());
    }

    [Fact]
    public async Task La_migracion_pone_C_a_los_generales_existentes()
    {
        // BD nueva llevada hasta la migración anterior, con un general y un personal "antiguos".
        var path = Path.Combine(Path.GetTempPath(), "horas-tests", $"mig-{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var options = new DbContextOptionsBuilder<HorasDbContext>().UseSqlite($"Data Source={path}").Options;
        var connectionString = $"Data Source={path}";
        try
        {
            await using (var db = new HorasDbContext(options))
            {
                var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
                var anterior = db.Database.GetMigrations().Single(m => m.EndsWith("_PresupuestoProyecto"));
                await migrator.MigrateAsync(anterior);
                await db.Database.ExecuteSqlRawAsync("""
                    INSERT INTO proyectos (codigo, nombre, tipo, creado_por, creado_en, presupuesto)
                    VALUES ('G1', 'General', 'General', 'test', '2026-01-01', 0),
                           (NULL, 'Personal', 'Personal', 'test', '2026-01-01', 0);
                    """);
                await migrator.MigrateAsync(); // aplica TipoPresupuestoProyecto
            }
            await using (var db = new HorasDbContext(options))
            {
                var tipos = await db.Proyectos.OrderBy(p => p.Nombre).Select(p => p.TipoPresupuesto).ToListAsync();
                Assert.Equal(["C", null], tipos); // General → C, Personal → sin tipo
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearPool(new Microsoft.Data.Sqlite.SqliteConnection(connectionString));
            File.Delete(path);
        }
    }
}
