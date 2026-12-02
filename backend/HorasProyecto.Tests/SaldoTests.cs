using System.Net.Http.Json;
using System.Text.Json;
using HorasProyecto.Api.Proyectos;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

/// <summary>Contabilidad de horas: Saldo = Presupuesto − horas vigentes de todos los usuarios (0 si no hay presupuesto).</summary>
public class SaldoTests
{
    private static async Task<int> GeneralConPresupuesto(TestApp app, double presupuesto)
    {
        var admin = app.As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "General", fechaDesde = Lunes.AddDays(-30), presupuesto });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();
        await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{id}", new { usuarios = new[] { Usuario, Otro } }), 200);
        return id;
    }

    private static async Task<JsonElement> FilaAdmin(TestApp app, int id) =>
        (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200))
            .GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);

    [Theory]
    [InlineData(100, 30, 70)]
    [InlineData(10, 12.5, -2.5)] // presupuesto superado: saldo negativo
    [InlineData(0, 50, 0)]       // sin presupuesto: 0
    public void Formula(double presupuesto, double horas, double saldo) =>
        Assert.Equal(saldo, Contabilidad.Saldo(presupuesto, horas));

    [Fact]
    public async Task Resta_las_horas_de_todos_los_usuarios()
    {
        using var app = new TestApp();
        var id = await GeneralConPresupuesto(app, 100);
        await app.ImputarAsync(Usuario, id, Lunes, 8);
        await app.ImputarAsync(Otro, id, Lunes, 6.5);
        await app.ImputarAsync(Usuario, id, Hoy, 4);

        var fila = await FilaAdmin(app, id);
        Assert.Equal(18.5, fila.GetProperty("horas").GetDouble());
        Assert.Equal(81.5, fila.GetProperty("saldo").GetDouble());
    }

    [Fact]
    public async Task Usa_las_horas_rectificadas_y_se_actualiza_al_borrar()
    {
        using var app = new TestApp();
        var id = await GeneralConPresupuesto(app, 20);
        var imp = await app.ImputarAsync(Usuario, id, Lunes, 8);
        var otra = await app.ImputarAsync(Otro, id, Lunes, 4);

        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/imputaciones/{imp}/rectificacion", new { horas = 5 }), 204);
        Assert.Equal(11, (await FilaAdmin(app, id)).GetProperty("saldo").GetDouble()); // 20 − (5 + 4)

        await Expect(await app.As(Otro).DeleteAsync($"/api/imputaciones/{otra}"), 204);
        Assert.Equal(15, (await FilaAdmin(app, id)).GetProperty("saldo").GetDouble()); // 20 − 5
    }

    [Fact]
    public async Task Contexto_del_modal_trae_presupuesto_y_saldo_global()
    {
        using var app = new TestApp();
        var id = await GeneralConPresupuesto(app, 40);
        await app.ImputarAsync(Otro, id, Lunes, 8);
        await app.ImputarAsync(Usuario, id, Lunes, 2);

        var ctx = await Expect(await app.As(Usuario).GetAsync($"/api/imputaciones/contexto?proyectoId={id}&fecha={Hoy:yyyy-MM-dd}"), 200);
        Assert.Equal(40, ctx.GetProperty("presupuesto").GetDouble());
        Assert.Equal(30, ctx.GetProperty("saldo").GetDouble());
        Assert.Equal(2, ctx.GetProperty("horasTotal").GetDouble()); // las del usuario, como antes
    }

    [Fact]
    public async Task Resumen_anual_lleva_presupuesto_y_saldo_y_cero_sin_presupuesto()
    {
        using var app = new TestApp();
        var general = await GeneralConPresupuesto(app, 50);
        var personal = await app.CrearPersonalAsync(Usuario, "Personal");
        await app.ImputarAsync(Usuario, general, Lunes, 3);
        await app.ImputarAsync(Otro, general, Lunes, 7);
        await app.ImputarAsync(Usuario, personal, Hoy, 2);

        var anual = await Expect(await app.As(Usuario).GetAsync("/api/imputaciones/anual?anio=2026&agrupacion=semana"), 200);
        var filas = anual.GetProperty("filas").EnumerateArray().ToDictionary(f => f.GetProperty("proyectoId").GetInt32());
        Assert.Equal(3, filas[general].GetProperty("total").GetDouble());       // solo las del usuario
        Assert.Equal(50, filas[general].GetProperty("presupuesto").GetDouble());
        Assert.Equal(40, filas[general].GetProperty("saldo").GetDouble());      // global: 50 − (3 + 7)
        Assert.Equal(0, filas[personal].GetProperty("presupuesto").GetDouble());
        Assert.Equal(0, filas[personal].GetProperty("saldo").GetDouble());
    }

    [Fact]
    public async Task Mis_proyectos_muestra_presupuesto_y_saldo()
    {
        using var app = new TestApp();
        var id = await GeneralConPresupuesto(app, 25);
        await app.ImputarAsync(Otro, id, Lunes, 5);

        var page = await Expect(await app.As(Usuario).GetAsync("/api/proyectos"), 200);
        var fila = page.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);
        Assert.Equal(0, fila.GetProperty("horas").GetDouble()); // las suyas
        Assert.Equal(25, fila.GetProperty("presupuesto").GetDouble());
        Assert.Equal(20, fila.GetProperty("saldo").GetDouble());
    }

    [Fact]
    public async Task El_saldo_no_se_puede_enviar_ni_modificar()
    {
        using var app = new TestApp();
        var id = await GeneralConPresupuesto(app, 10);
        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "G1", nombre = "General", fechaDesde = Lunes.AddDays(-30), presupuesto = 10, saldo = 999 }), 204);
        Assert.Equal(10, (await FilaAdmin(app, id)).GetProperty("saldo").GetDouble());
    }
}
