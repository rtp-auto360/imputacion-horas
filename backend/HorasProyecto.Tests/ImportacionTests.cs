using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class ImportacionTests
{
    private static readonly string[] Cabecera = ["codigo_proyecto", "proyecto", "fase", "fecha_inicio", "fecha_fin", "cliente", "usuario", "nombre_usuario"];

    /// <summary>Excel con el mismo formato que datos.xlsx. Las fechas se escriben como fechas de Excel.</summary>
    private static byte[] Excel(params object?[][] filas)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("datos");
        for (var c = 0; c < Cabecera.Length; c++) ws.Cell(1, c + 1).Value = Cabecera[c];
        for (var r = 0; r < filas.Length; r++)
        {
            for (var c = 0; c < filas[r].Length; c++)
            {
                var cell = ws.Cell(r + 2, c + 1);
                switch (filas[r][c])
                {
                    case null: break;
                    case DateOnly d: cell.Value = d.ToDateTime(TimeOnly.MinValue); break;
                    case var v: cell.Value = v.ToString(); break;
                }
            }
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static object?[] Fila(string codigo, string? fase, string usuario, string nombre = "Proyecto", string? cliente = "Cliente",
        DateOnly? desde = null, DateOnly? hasta = null) =>
        [codigo, nombre, fase, desde ?? new DateOnly(2026, 1, 1), hasta ?? new DateOnly(2026, 12, 31), cliente, usuario, "Nombre"];

    private static async Task<(int Status, JsonElement Body)> Importar(TestApp app, byte[] excel, bool aplicar)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(excel);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "archivo", "datos.xlsx");
        var r = await app.As(Admin).PostAsync($"/api/admin/importacion/proyectos?aplicar={aplicar.ToString().ToLowerInvariant()}", content);
        var body = await r.Content.ReadAsStringAsync();
        return ((int)r.StatusCode, body.Length > 0 ? JsonDocument.Parse(body).RootElement.Clone() : default);
    }

    private static async Task<JsonElement> Generales(TestApp app) =>
        (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales?sort=fase"), 200)).GetProperty("items");

    [Fact]
    public async Task Simular_no_guarda_nada()
    {
        using var app = new TestApp();
        var (status, r) = await Importar(app, Excel(Fila("P1", null, Usuario)), aplicar: false);
        Assert.Equal(200, status);
        Assert.False(r.GetProperty("aplicado").GetBoolean());
        Assert.Equal(1, r.GetProperty("crear").GetInt32());
        Assert.Equal(1, r.GetProperty("asignacionesNuevas").GetInt32());
        Assert.Equal(0, (await Generales(app)).GetArrayLength());
    }

    [Fact]
    public async Task Crea_un_proyecto_por_codigo_y_fase_con_sus_fechas_y_usuarios()
    {
        using var app = new TestApp();
        var excel = Excel(
            Fila("p205", "Chatbot", Usuario, "Plataforma del dato", "Ideauto", new DateOnly(2025, 12, 1), new DateOnly(2026, 7, 31)),
            Fila("P205", "Normalización", Otro, "Plataforma del dato", "Ideauto", new DateOnly(2026, 5, 20), new DateOnly(2026, 8, 7)),
            Fila("P205", "Normalización", Usuario, "Plataforma del dato", "Ideauto", new DateOnly(2026, 5, 20), new DateOnly(2026, 8, 7)),
            Fila("P46A", null, Usuario, "GPyRU OyM", "Masorange"));
        var (status, r) = await Importar(app, excel, aplicar: true);
        Assert.Equal(200, status);
        Assert.True(r.GetProperty("aplicado").GetBoolean());
        Assert.Equal(3, r.GetProperty("crear").GetInt32());
        Assert.Equal(4, r.GetProperty("asignacionesNuevas").GetInt32());

        var generales = await Generales(app);
        Assert.Equal(3, generales.GetArrayLength());
        var chatbot = generales.EnumerateArray().Single(p => p.GetProperty("fase").GetString() == "Chatbot");
        Assert.Equal("P205", chatbot.GetProperty("codigo").GetString());
        Assert.Equal("2025-12-01", chatbot.GetProperty("fechaDesde").GetString());
        Assert.Equal(1, chatbot.GetProperty("usuarios").GetInt32());

        // El usuario puede imputar en la fase que le toca, dentro de su rango.
        var normalizacion = generales.EnumerateArray().Single(p => p.GetProperty("fase").GetString() == "Normalización");
        var id = normalizacion.GetProperty("id").GetInt32();
        await Expect(await app.As(Otro).PostAsJsonAsync("/api/imputaciones", new { proyectoId = id, fecha = new DateOnly(2026, 6, 1), horas = 2 }), 201);
    }

    [Fact]
    public async Task Reimportar_es_idempotente_y_actualiza_cambios()
    {
        using var app = new TestApp();
        await Importar(app, Excel(Fila("P1", null, Usuario, "Nombre viejo")), aplicar: true);

        var (_, igual) = await Importar(app, Excel(Fila("P1", null, Usuario, "Nombre viejo")), aplicar: true);
        Assert.Equal(1, igual.GetProperty("sinCambios").GetInt32());
        Assert.Equal(0, igual.GetProperty("asignacionesNuevas").GetInt32());

        var (_, cambio) = await Importar(app, Excel(Fila("P1", null, Usuario, "Nombre nuevo"), Fila("P1", null, Otro, "Nombre nuevo")), aplicar: true);
        Assert.Equal(1, cambio.GetProperty("actualizar").GetInt32());
        Assert.Equal(1, cambio.GetProperty("asignacionesNuevas").GetInt32());

        var p = (await Generales(app))[0];
        Assert.Equal("Nombre nuevo", p.GetProperty("nombre").GetString());
        Assert.Equal(2, p.GetProperty("usuarios").GetInt32());
    }

    [Fact]
    public async Task Usuarios_sin_acceso_generan_un_aviso_y_no_se_asignan()
    {
        using var app = new TestApp();
        var (_, r) = await Importar(app, Excel(
            Fila("P1", null, SinRol), Fila("P2", null, SinRol), Fila("P1", null, "noexiste@berocam.es"),
            Fila("P1", null, Inactivo), Fila("P1", null, Usuario)), aplicar: true);
        Assert.True(r.GetProperty("aplicado").GetBoolean());
        var avisos = r.GetProperty("avisos").EnumerateArray().Select(a => a.GetString()!).ToList();
        Assert.Equal(3, avisos.Count); // uno por usuario, no por fila
        Assert.Contains(avisos, a => a.Contains(SinRol) && a.Contains("no tiene rol") && a.Contains("P1") && a.Contains("P2"));
        Assert.Contains(avisos, a => a.Contains(Inactivo) && a.Contains("inactivo"));
        Assert.Contains(avisos, a => a.Contains("noexiste@berocam.es") && a.Contains("no existe"));
        Assert.Equal(1, r.GetProperty("asignacionesNuevas").GetInt32());
    }

    [Fact]
    public async Task Filas_repetidas_y_vacias_se_ignoran()
    {
        using var app = new TestApp();
        var (_, r) = await Importar(app, Excel(Fila("P1", null, Usuario), Fila("P1", null, Usuario), new object?[8]), aplicar: false);
        Assert.Equal(1, r.GetProperty("filasRepetidas").GetInt32());
        Assert.Equal(1, r.GetProperty("asignacionesNuevas").GetInt32());
        Assert.Empty(r.GetProperty("errores").EnumerateArray());
    }

    [Fact]
    public async Task Con_errores_no_se_aplica_nada()
    {
        using var app = new TestApp();
        var excel = Excel(
            Fila("P1", null, Usuario),
            Fila("MAL-01", null, Usuario),                         // código no válido
            Fila("P2", null, Usuario, "Uno"), Fila("P2", null, Otro, "Otro nombre")); // datos inconsistentes
        var (simStatus, sim) = await Importar(app, excel, aplicar: false);
        Assert.Equal(200, simStatus);
        Assert.Equal(2, sim.GetProperty("errores").GetArrayLength());

        var (status, _) = await Importar(app, excel, aplicar: true);
        Assert.Equal(400, status);
        Assert.Equal(0, (await Generales(app)).GetArrayLength());
    }

    [Fact]
    public async Task Archivo_no_valido_o_sin_columnas()
    {
        using var app = new TestApp();
        var (s1, _) = await Importar(app, "no es un excel"u8.ToArray(), aplicar: false);
        Assert.Equal(400, s1);

        using var wb = new XLWorkbook();
        wb.AddWorksheet("x").Cell(1, 1).Value = "otra_cosa";
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        var (s2, body) = await Importar(app, ms.ToArray(), aplicar: false);
        Assert.Equal(400, s2);
        Assert.Contains("codigo_proyecto", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Solo_admin_importa()
    {
        using var app = new TestApp();
        using var content = new MultipartFormDataContent { { new ByteArrayContent(Excel(Fila("P1", null, Usuario))), "archivo", "d.xlsx" } };
        await Expect(await app.As(Usuario).PostAsync("/api/admin/importacion/proyectos", content), 403);
    }
}

public class CodigoFaseTests
{
    private static Task<HttpResponseMessage> Crear(TestApp app, string codigo, string? fase) =>
        app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales", new { codigo, nombre = "X", fase, fechaDesde = Hoy });

    [Fact]
    public async Task Mismo_codigo_con_distinta_fase_se_permite()
    {
        using var app = new TestApp();
        await Expect(await Crear(app, "P205", "Chatbot"), 201);
        await Expect(await Crear(app, "P205", "Normalización"), 201);
        await Expect(await Crear(app, "P205", null), 201);
    }

    [Fact]
    public async Task Mismo_codigo_y_fase_o_ambos_sin_fase_no_se_permite()
    {
        using var app = new TestApp();
        await Expect(await Crear(app, "P205", "Chatbot"), 201);
        await Expect(await Crear(app, "p205", "Chatbot"), 409);
        await Expect(await Crear(app, "P1", null), 201);
        await Expect(await Crear(app, "P1", null), 409);
    }

    [Fact]
    public async Task El_indice_unico_de_la_base_de_datos_tambien_lo_impide()
    {
        using var app = new TestApp();
        await Expect(await Crear(app, "P1", null), 201);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HorasProyecto.Api.Data.HorasDbContext>();
        db.Proyectos.Add(new HorasProyecto.Api.Data.Proyecto
        {
            Tipo = HorasProyecto.Api.Data.TipoProyecto.General, Codigo = "P1", Nombre = "Dup", CreadoPor = "test", CreadoEn = DateTime.UtcNow,
        });
        await Assert.ThrowsAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => db.SaveChangesAsync());
    }
}
