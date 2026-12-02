using System.Net.Http.Json;
using System.Text.Json;
using HorasProyecto.Api.Proyectos;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

/// <summary>
/// Saldo según el tipo de presupuesto: C desde siempre, A año, M mes, S semana (lunes-domingo),
/// del periodo que contiene hoy (01/12/2026 en las pruebas).
/// </summary>
public class SaldoPeriodoTests
{
    private static readonly DateOnly ViernesAnterior = new(2026, 11, 27);

    private static async Task<int> General(TestApp app, string tipo, double presupuesto, DateOnly? desde = null)
    {
        var admin = app.As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "General", fechaDesde = desde ?? new DateOnly(2026, 1, 1), presupuesto, tipoPresupuesto = tipo });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();
        await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{id}", new { usuarios = new[] { Usuario, Otro } }), 200);
        return id;
    }

    private static async Task<JsonElement> Fila(TestApp app, int id) =>
        (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200))
            .GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);

    [Fact]
    public async Task Cerrado_resta_todas_las_horas()
    {
        using var app = new TestApp();
        var id = await General(app, "C", 20);
        await app.ImputarAsync(Otro, id, new DateOnly(2026, 3, 2), 5);
        await app.ImputarAsync(Usuario, id, Hoy, 3);

        var fila = await Fila(app, id);
        Assert.Equal(12, fila.GetProperty("saldo").GetDouble());
        Assert.Equal("total", fila.GetProperty("saldoPeriodo").GetString());
    }

    [Fact]
    public async Task Mensual_solo_resta_las_horas_del_mes_en_curso()
    {
        using var app = new TestApp();
        var id = await General(app, "M", 10);
        await app.ImputarAsync(Otro, id, ViernesAnterior, 5); // noviembre: no cuenta
        await app.ImputarAsync(Usuario, id, Hoy, 3);          // diciembre

        var fila = await Fila(app, id);
        Assert.Equal(7, fila.GetProperty("saldo").GetDouble());
        Assert.Equal("diciembre 2026", fila.GetProperty("saldoPeriodo").GetString());
    }

    [Fact]
    public async Task Semanal_solo_resta_las_horas_de_lunes_a_domingo_de_esta_semana()
    {
        using var app = new TestApp();
        var id = await General(app, "S", 10);
        await app.ImputarAsync(Otro, id, ViernesAnterior, 4); // semana anterior: no cuenta
        await app.ImputarAsync(Otro, id, Lunes, 2);
        await app.ImputarAsync(Usuario, id, Hoy, 1);

        var fila = await Fila(app, id);
        Assert.Equal(7, fila.GetProperty("saldo").GetDouble());
        Assert.Equal("semana del 30/11 al 06/12/2026", fila.GetProperty("saldoPeriodo").GetString());
    }

    [Fact]
    public async Task Anual_solo_resta_las_horas_del_anio_y_el_resumen_usa_el_anio_consultado()
    {
        using var app = new TestApp();
        var id = await General(app, "A", 10, desde: new DateOnly(2025, 12, 1));
        await app.ImputarAsync(Usuario, id, new DateOnly(2025, 12, 15), 4); // 2025
        await app.ImputarAsync(Usuario, id, Hoy, 3);                       // 2026

        var fila = await Fila(app, id);
        Assert.Equal(7, fila.GetProperty("saldo").GetDouble());
        Assert.Equal("año 2026", fila.GetProperty("saldoPeriodo").GetString());

        // Resumen anual de 2025: saldo de ese año (referencia 31/12/2025).
        var anual = await Expect(await app.As(Usuario).GetAsync("/api/imputaciones/anual?anio=2025&agrupacion=mes"), 200);
        var fila2025 = anual.GetProperty("filas")[0];
        Assert.Equal(6, fila2025.GetProperty("saldo").GetDouble());
        Assert.Equal("año 2025", fila2025.GetProperty("saldoPeriodo").GetString());
    }

    [Fact]
    public async Task El_modal_y_mis_proyectos_usan_el_periodo_en_curso()
    {
        using var app = new TestApp();
        var id = await General(app, "M", 10);
        await app.ImputarAsync(Otro, id, ViernesAnterior, 5);
        await app.ImputarAsync(Otro, id, Hoy, 2);

        var ctx = await Expect(await app.As(Usuario).GetAsync($"/api/imputaciones/contexto?proyectoId={id}&fecha={Hoy:yyyy-MM-dd}"), 200);
        Assert.Equal(8, ctx.GetProperty("saldo").GetDouble());
        Assert.Equal("diciembre 2026", ctx.GetProperty("saldoPeriodo").GetString());

        var mis = (await Expect(await app.As(Usuario).GetAsync("/api/proyectos"), 200)).GetProperty("items")[0];
        Assert.Equal(8, mis.GetProperty("saldo").GetDouble());
        Assert.Equal("diciembre 2026", mis.GetProperty("saldoPeriodo").GetString());
    }

    [Fact]
    public async Task Cambiar_el_tipo_cambia_el_calculo_al_momento()
    {
        using var app = new TestApp();
        var id = await General(app, "C", 10);
        await app.ImputarAsync(Otro, id, ViernesAnterior, 5);
        await app.ImputarAsync(Otro, id, Hoy, 2);
        Assert.Equal(3, (await Fila(app, id)).GetProperty("saldo").GetDouble());

        await Expect(await app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "G1", nombre = "General", fechaDesde = new DateOnly(2026, 1, 1), presupuesto = 10, tipoPresupuesto = "S" }), 204);
        Assert.Equal(8, (await Fila(app, id)).GetProperty("saldo").GetDouble());
    }

    [Theory]
    [InlineData(2026, "2026-12-01")]
    [InlineData(2025, "2025-12-31")]
    [InlineData(2027, "2027-01-01")]
    public void Referencia_del_resumen_anual(int anio, string esperada) =>
        Assert.Equal(DateOnly.Parse(esperada), Contabilidad.ReferenciaAnual(anio, Hoy));

    [Fact]
    public void Sin_presupuesto_no_hay_periodo()
    {
        Assert.Equal(0, Contabilidad.Saldo(0, 25));
    }
}
