using System.Net.Http.Json;
using System.Text.Json;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class ResumenProyectosTests
{
    /// <summary>General con presupuesto, asignado a Usuario y Otro, con horas de ambos.</summary>
    private static async Task<int> Escenario(TestApp app, string? supervisor = null)
    {
        var admin = app.As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales", new
        {
            codigo = "P1", nombre = "Proyecto", cliente = "Cliente", fechaDesde = new DateOnly(2026, 1, 1),
            fechaHasta = new DateOnly(2026, 11, 30), presupuesto = 100, supervisorEmail = supervisor,
        });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();
        await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{id}", new { usuarios = new[] { Usuario, Otro } }), 200);
        await app.ImputarAsync(Usuario, id, Lunes, 6);
        await app.ImputarAsync(Usuario, id, Lunes.AddDays(-3), 2);
        await app.ImputarAsync(Otro, id, Lunes, 4);
        return id;
    }

    private static async Task<List<JsonElement>> Personas(TestApp app, string email, int id) =>
        (await Expect(await app.As(email).GetAsync($"/api/resumen-proyectos/{id}/personas?sort=email"), 200))
            .GetProperty("items").EnumerateArray().ToList();

    [Fact]
    public async Task Situacion_del_proyecto_con_todas_las_cifras()
    {
        using var app = new TestApp();
        var id = await Escenario(app);
        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/asignaciones/usuario/{Admin}", new { proyectos = new[] { id } }), 200);

        var s = await Expect(await app.As(Usuario).GetAsync($"/api/resumen-proyectos/{id}"), 200);
        Assert.Equal("2026-01-01", s.GetProperty("fechaDesde").GetString());
        Assert.Equal("2026-11-30", s.GetProperty("fechaHasta").GetString());
        Assert.Equal(3, s.GetProperty("personas").GetInt32());          // Usuario, Otro, Admin (asignados)
        Assert.Equal(2, s.GetProperty("personasConHoras").GetInt32());
        Assert.Equal(12, s.GetProperty("horas").GetDouble());
        Assert.Equal(100, s.GetProperty("presupuesto").GetDouble());
        Assert.Equal(88, s.GetProperty("saldo").GetDouble());
        Assert.False(s.GetProperty("veTodasLasPersonas").GetBoolean());
    }

    [Fact]
    public async Task Usuario_normal_solo_ve_su_fila()
    {
        using var app = new TestApp();
        var id = await Escenario(app);
        var filas = await Personas(app, Usuario, id);
        var fila = Assert.Single(filas);
        Assert.Equal(Usuario, fila.GetProperty("email").GetString());
        Assert.Equal(8, fila.GetProperty("horas").GetDouble());
        Assert.Equal(2, fila.GetProperty("dias").GetInt32());
        Assert.Equal("2026-11-30", fila.GetProperty("ultimaImputacion").GetString());
    }

    [Fact]
    public async Task Admin_ve_todas_las_personas()
    {
        using var app = new TestApp();
        var id = await Escenario(app);
        var filas = await Personas(app, Admin, id);
        Assert.Equal([Otro, Usuario], filas.Select(f => f.GetProperty("email").GetString()));
        Assert.True((await Expect(await app.As(Admin).GetAsync($"/api/resumen-proyectos/{id}"), 200)).GetProperty("veTodasLasPersonas").GetBoolean());
    }

    [Fact]
    public async Task Supervisor_ve_todas_las_personas_aunque_no_este_asignado()
    {
        using var app = new TestApp();
        var id = await Escenario(app, supervisor: Otro);
        // Otro está asignado; hacemos supervisor a Usuario para probar también sin asignación.
        var id2 = (await Expect(await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "P2", nombre = "Sup", fechaDesde = new DateOnly(2026, 1, 1), supervisorEmail = Usuario }), 201)).GetProperty("id").GetInt32();

        Assert.Equal(2, (await Personas(app, Otro, id)).Count);
        var lista = (await Expect(await app.As(Usuario).GetAsync("/api/resumen-proyectos/proyectos"), 200)).EnumerateArray().ToList();
        Assert.Contains(lista, p => p.GetProperty("id").GetInt32() == id2 && p.GetProperty("esSupervisor").GetBoolean());
    }

    [Fact]
    public async Task Selector_sin_mirar_fechas_y_solo_asignados_o_supervisados()
    {
        using var app = new TestApp();
        var id = await Escenario(app);                                       // terminó el 30/11
        var futuro = await app.CrearGeneralAsync("FUT", new DateOnly(2027, 3, 1), null, Usuario);
        var ajeno = await app.CrearGeneralAsync("AJENO", Hoy);
        await app.CrearPersonalAsync(Usuario, "Personal");

        var ids = (await Expect(await app.As(Usuario).GetAsync("/api/resumen-proyectos/proyectos"), 200))
            .EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(new[] { futuro, id }.Order(), ids.Order());                      // ni el ajeno ni los personales

        await Expect(await app.As(Usuario).GetAsync($"/api/resumen-proyectos/{ajeno}"), 404);
        await Expect(await app.As(Usuario).GetAsync($"/api/resumen-proyectos/{ajeno}/personas"), 404);

        var todos = (await Expect(await app.As(Admin).GetAsync("/api/resumen-proyectos/proyectos"), 200)).GetArrayLength();
        Assert.Equal(3, todos);                                               // admin: todos los generales
    }

    [Fact]
    public async Task Quien_tiene_horas_sin_estar_asignado_cuenta_y_sale_en_personas()
    {
        using var app = new TestApp();
        var id = await Escenario(app);
        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{id}", new { usuarios = new[] { Usuario } }), 200);

        var s = await Expect(await app.As(Admin).GetAsync($"/api/resumen-proyectos/{id}"), 200);
        Assert.Equal(2, s.GetProperty("personas").GetInt32());
        var otro = (await Personas(app, Admin, id)).Single(f => f.GetProperty("email").GetString() == Otro);
        Assert.False(otro.GetProperty("asignado").GetBoolean());
        Assert.Equal(4, otro.GetProperty("horas").GetDouble());
    }

    [Fact]
    public async Task Impersonando_ve_lo_que_veria_el_usuario()
    {
        using var app = new TestApp();
        var id = await Escenario(app);
        var filas = (await Expect(await app.As(Admin, impersonate: Usuario).GetAsync($"/api/resumen-proyectos/{id}/personas"), 200))
            .GetProperty("items").EnumerateArray().ToList();
        Assert.Single(filas);
    }
}
