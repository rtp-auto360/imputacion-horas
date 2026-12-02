using System.Net.Http.Json;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class ProyectosTests
{
    [Theory]
    [InlineData("ab-1")]
    [InlineData("abcdefghijk")]
    [InlineData("")]
    [InlineData("con espacio")]
    public async Task General_rechaza_codigo_no_valido_u_omitido(string codigo)
    {
        using var app = new TestApp();
        var r = await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales", new { codigo, nombre = "X", fechaDesde = Hoy });
        await Expect(r, 400);
    }

    [Fact]
    public async Task General_guarda_el_codigo_en_mayusculas_y_no_admite_duplicados()
    {
        using var app = new TestApp();
        await app.CrearGeneralAsync("p46a", Hoy);
        var r = await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales", new { codigo = "P46A", nombre = "Otro", fechaDesde = Hoy });
        await Expect(r, 409);

        var page = await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200);
        Assert.Equal("P46A", page.GetProperty("items")[0].GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task General_exige_fecha_desde_y_hasta_no_anterior()
    {
        using var app = new TestApp();
        var admin = app.As(Admin);
        await Expect(await admin.PostAsJsonAsync("/api/admin/proyectos/generales", new { codigo = "A1", nombre = "X" }), 400);
        await Expect(await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "A1", nombre = "X", fechaDesde = Hoy, fechaHasta = Hoy.AddDays(-1) }), 400);
    }

    [Fact]
    public async Task Personal_admite_codigo_vacio_o_repetido_y_guarda_cliente_y_fase()
    {
        using var app = new TestApp();
        await app.CrearGeneralAsync("GEN1", Hoy);
        var user = app.As(Usuario);
        await Expect(await user.PostAsJsonAsync("/api/proyectos", new { nombre = "Sin código" }), 201);
        await Expect(await user.PostAsJsonAsync("/api/proyectos", new { codigo = "gen1", nombre = "Repite", cliente = "Masorange", fase = "OyM" }), 201);

        var page = await Expect(await user.GetAsync("/api/proyectos?f.cliente=masor"), 200);
        Assert.Equal(1, page.GetProperty("filtered").GetInt32());
        Assert.Equal("OyM", page.GetProperty("items")[0].GetProperty("fase").GetString());
    }

    [Fact]
    public async Task Usuario_solo_ve_sus_personales_y_los_generales_asignados()
    {
        using var app = new TestApp();
        await app.CrearGeneralAsync("ASIG", Hoy, null, Usuario);
        await app.CrearGeneralAsync("NOASIG", Hoy);
        await app.CrearPersonalAsync(Usuario, "Mío");
        await app.CrearPersonalAsync(Otro, "De otro");

        var page = await Expect(await app.As(Usuario).GetAsync("/api/proyectos?sort=nombre"), 200);
        var nombres = page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("nombre").GetString()).ToList();
        Assert.Equal(["Mío", "Proyecto ASIG"], nombres);
    }

    [Fact]
    public async Task Usuario_no_modifica_generales_ni_personales_ajenos()
    {
        using var app = new TestApp();
        var general = await app.CrearGeneralAsync("GEN1", Hoy, null, Usuario);
        var ajeno = await app.CrearPersonalAsync(Otro);
        var user = app.As(Usuario);
        await Expect(await user.PutAsJsonAsync($"/api/proyectos/{general}", new { nombre = "hack" }), 404);
        await Expect(await user.PutAsJsonAsync($"/api/proyectos/{ajeno}", new { nombre = "hack" }), 404);
        await Expect(await user.DeleteAsync($"/api/proyectos/{ajeno}"), 404);
    }

    [Fact]
    public async Task Usuario_no_borra_personal_con_horas_pero_si_sin_horas()
    {
        using var app = new TestApp();
        var conHoras = await app.CrearPersonalAsync(Usuario, "Con horas");
        var sinHoras = await app.CrearPersonalAsync(Usuario, "Sin horas");
        await app.ImputarAsync(Usuario, conHoras, Lunes, 2.5);

        var r = await app.As(Usuario).DeleteAsync($"/api/proyectos/{conHoras}");
        await Expect(r, 409);
        Assert.Contains("2,5 h", await Detail(r));
        await Expect(await app.As(Usuario).DeleteAsync($"/api/proyectos/{sinHoras}"), 204);
    }

    [Fact]
    public async Task Admin_borra_proyecto_con_horas_solo_confirmando_y_se_borran_las_imputaciones()
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("GEN1", Lunes, null, Usuario, Otro);
        await app.ImputarAsync(Usuario, id, Lunes, 3);
        await app.ImputarAsync(Otro, id, Hoy, 4);
        var admin = app.As(Admin);

        var impacto = await Expect(await admin.GetAsync($"/api/admin/proyectos/{id}/impacto"), 200);
        Assert.Equal(7, impacto.GetProperty("horas").GetDouble());
        Assert.Equal(2, impacto.GetProperty("usuarios").GetInt32());

        await Expect(await admin.DeleteAsync($"/api/admin/proyectos/{id}"), 409);
        await Expect(await admin.DeleteAsync($"/api/admin/proyectos/{id}?confirmar=true"), 200);

        var imps = await Expect(await admin.GetAsync("/api/admin/imputaciones"), 200);
        Assert.Equal(0, imps.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task No_se_puede_cambiar_el_rango_si_deja_horas_fuera()
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("GEN1", Lunes.AddDays(-20), null, Usuario);
        await app.ImputarAsync(Usuario, id, Lunes.AddDays(-10), 2);

        var r = await app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "GEN1", nombre = "X", fechaDesde = Lunes.AddDays(-5) });
        await Expect(r, 409);
    }

    [Fact]
    public async Task Admin_lista_personales_filtrando_por_usuario()
    {
        using var app = new TestApp();
        await app.CrearPersonalAsync(Usuario, "A");
        await app.CrearPersonalAsync(Otro, "B");
        var page = await Expect(await app.As(Admin).GetAsync($"/api/admin/proyectos/personales?usuario={Otro}"), 200);
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal("B", page.GetProperty("items")[0].GetProperty("nombre").GetString());
    }

    [Fact]
    public async Task Asignaciones_en_ambos_sentidos_y_solo_a_usuarios_con_rol()
    {
        using var app = new TestApp();
        var g1 = await app.CrearGeneralAsync("G1", Hoy);
        var g2 = await app.CrearGeneralAsync("G2", Hoy);
        var personal = await app.CrearPersonalAsync(Usuario);
        var admin = app.As(Admin);

        var r1 = await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{g1}", new { usuarios = new[] { Usuario, Otro } }), 200);
        Assert.Equal(2, r1.GetProperty("altas").GetInt32());

        var r2 = await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/usuario/{Usuario}", new { proyectos = new[] { g2 } }), 200);
        Assert.Equal(1, r2.GetProperty("altas").GetInt32());
        Assert.Equal(1, r2.GetProperty("bajas").GetInt32()); // g1 desasignado

        await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{g1}", new { usuarios = new[] { SinRol } }), 400);

        // Listado "Todas las asignaciones": lleva el cliente del proyecto y se puede filtrar por él.
        await Expect(await admin.PutAsJsonAsync($"/api/admin/proyectos/{g2}",
            new { codigo = "G2", nombre = "Proyecto G2", cliente = "Masorange", fechaDesde = Hoy }), 204);
        var todas = await Expect(await admin.GetAsync("/api/admin/asignaciones?f.cliente=masor"), 200);
        Assert.Equal(1, todas.GetProperty("filtered").GetInt32());
        Assert.Equal("Masorange", todas.GetProperty("items")[0].GetProperty("cliente").GetString());
        await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/usuario/{Usuario}", new { proyectos = new[] { personal } }), 400);
    }
}
