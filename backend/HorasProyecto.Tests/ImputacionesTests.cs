using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class ImputacionesTests
{
    private static async Task<HttpResponseMessage> Imputar(TestApp app, string email, int proyectoId, DateOnly fecha, double horas) =>
        await app.As(email).PostAsJsonAsync("/api/imputaciones", new { proyectoId, fecha, horas });

    [Fact]
    public async Task Una_sola_imputacion_por_proyecto_usuario_y_dia()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await app.ImputarAsync(Usuario, p, Lunes, 4);
        await Expect(await Imputar(app, Usuario, p, Lunes, 1), 409);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.25)]
    [InlineData(2.3)]
    public async Task Horas_deben_ser_positivas_y_en_fracciones_de_media(double horas)
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await Expect(await Imputar(app, Usuario, p, Lunes, horas), 400);
    }

    [Fact]
    public async Task Maximo_diario_suma_todos_los_proyectos()
    {
        using var app = new TestApp();
        var a = await app.CrearPersonalAsync(Usuario, "A");
        var b = await app.CrearPersonalAsync(Usuario, "B");
        await app.ImputarAsync(Usuario, a, Lunes, 5);

        var r = await Imputar(app, Usuario, b, Lunes, 3.5);
        await Expect(r, 400);
        Assert.Contains("máximo", await Detail(r));
        await Expect(await Imputar(app, Usuario, b, Lunes, 3), 201); // llega justo a 8
    }

    [Fact]
    public async Task No_se_imputa_en_fechas_futuras()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await Expect(await Imputar(app, Usuario, p, Hoy.AddDays(1), 1), 400);
        await Expect(await Imputar(app, Usuario, p, Hoy, 1), 201);
    }

    [Fact]
    public async Task Hoy_es_la_fecha_de_Madrid_no_la_UTC()
    {
        // 30/11 a las 23:30 UTC ya es 01/12 en Madrid: imputar el 01/12 no es "futuro".
        using var app = new TestApp(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
        var p = await app.CrearPersonalAsync(Usuario);
        await Expect(await Imputar(app, Usuario, p, Hoy, 1), 201);
        await Expect(await Imputar(app, Usuario, p, Hoy.AddDays(1), 1), 400);
    }

    [Fact]
    public async Task Fines_de_semana_segun_configuracion()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        var sabado = new DateOnly(2026, 11, 28);
        await Expect(await Imputar(app, Usuario, p, sabado, 2), 400);

        await Expect(await app.As(Admin).PutAsJsonAsync("/api/configuracion",
            new { intranetDbPath = (string?)null, maxHorasDia = 8, permitirFinDeSemana = true }), 200);
        await Expect(await Imputar(app, Usuario, p, sabado, 2), 201);
    }

    [Fact]
    public async Task Maximo_diario_configurable()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await Expect(await app.As(Admin).PutAsJsonAsync("/api/configuracion",
            new { intranetDbPath = (string?)null, maxHorasDia = 6, permitirFinDeSemana = false }), 200);
        await Expect(await Imputar(app, Usuario, p, Lunes, 6.5), 400);
        await Expect(await Imputar(app, Usuario, p, Lunes, 6), 201);
    }

    [Fact]
    public async Task General_solo_dentro_de_su_rango_y_si_esta_asignado()
    {
        using var app = new TestApp();
        var g = await app.CrearGeneralAsync("G1", Hoy, Hoy.AddDays(30), Usuario);
        await Expect(await Imputar(app, Usuario, g, Lunes, 1), 400);   // antes del rango
        await Expect(await Imputar(app, Usuario, g, Hoy, 1), 201);
        await Expect(await Imputar(app, Otro, g, Hoy, 1), 404);        // no asignado
        await Expect(await Imputar(app, Admin, g, Hoy, 1), 404);       // el admin también necesita asignación
    }

    [Fact]
    public async Task Proyecto_personal_ajeno_no_es_imputable()
    {
        using var app = new TestApp();
        var ajeno = await app.CrearPersonalAsync(Otro);
        await Expect(await Imputar(app, Usuario, ajeno, Lunes, 1), 404);
    }

    [Fact]
    public async Task Guardar_dias_crea_modifica_y_borra_en_una_sola_operacion()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await app.ImputarAsync(Usuario, p, Lunes, 4);
        await app.ImputarAsync(Usuario, p, Lunes.AddDays(-3), 2); // viernes anterior

        var dias = new object[]
        {
            new { fecha = Lunes, horas = 6.5 },                     // modificar
            new { fecha = Hoy, horas = 3 },                          // crear
            new { fecha = Lunes.AddDays(-3), horas = (double?)null }, // borrar
            new { fecha = Hoy.AddDays(2), horas = (double?)null },   // futuro vacío: sin cambios, no se valida
        };
        await Expect(await app.As(Usuario).PutAsJsonAsync($"/api/imputaciones/proyecto/{p}", new { dias }), 204);

        var resumen = await Expect(await app.As(Usuario).GetAsync($"/api/imputaciones/resumen?desde={Lunes.AddDays(-7):yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}"), 200);
        Assert.Equal(9.5, resumen.GetProperty("total").GetDouble());
    }

    [Fact]
    public async Task Guardar_dias_es_todo_o_nada()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        var dias = new object[] { new { fecha = Lunes, horas = 4 }, new { fecha = Hoy.AddDays(1), horas = 2 } };
        await Expect(await app.As(Usuario).PutAsJsonAsync($"/api/imputaciones/proyecto/{p}", new { dias }), 400);

        var resumen = await Expect(await app.As(Usuario).GetAsync($"/api/imputaciones/resumen?desde={Lunes:yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}"), 200);
        Assert.Equal(0, resumen.GetProperty("total").GetDouble());
    }

    [Fact]
    public async Task Rectificacion_conserva_imputadas_bloquea_al_consultor_y_se_puede_deshacer()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        var id = await app.ImputarAsync(Usuario, p, Lunes, 6);
        var admin = app.As(Admin);
        var user = app.As(Usuario);

        await Expect(await admin.PutAsJsonAsync($"/api/admin/imputaciones/{id}/rectificacion", new { horas = 4.5 }), 204);

        var resumen = await Expect(await user.GetAsync($"/api/imputaciones/resumen?desde={Lunes:yyyy-MM-dd}&hasta={Lunes:yyyy-MM-dd}"), 200);
        var dia = resumen.GetProperty("proyectos")[0].GetProperty("dias")[0];
        Assert.Equal(4.5, dia.GetProperty("horas").GetDouble());
        Assert.Equal(6, dia.GetProperty("horasImputadas").GetDouble());
        Assert.True(dia.GetProperty("rectificada").GetBoolean());
        Assert.Equal(4.5, resumen.GetProperty("total").GetDouble()); // los totales usan las rectificadas

        await Expect(await user.DeleteAsync($"/api/imputaciones/{id}"), 409);
        await Expect(await user.PutAsJsonAsync($"/api/imputaciones/proyecto/{p}", new { dias = new[] { new { fecha = Lunes, horas = 2 } } }), 409);
        await Expect(await user.DeleteAsync($"/api/imputaciones/proyecto/{p}?desde={Lunes:yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}"), 409);

        await Expect(await admin.DeleteAsync($"/api/admin/imputaciones/{id}/rectificacion"), 204);
        await Expect(await user.DeleteAsync($"/api/imputaciones/{id}"), 204);
    }

    [Fact]
    public async Task Rectificar_a_cero_deja_de_contar_y_no_aplica_el_maximo_diario()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        var id = await app.ImputarAsync(Usuario, p, Lunes, 8);
        var admin = app.As(Admin);
        await Expect(await admin.PutAsJsonAsync($"/api/admin/imputaciones/{id}/rectificacion", new { horas = 10 }), 204);
        await Expect(await admin.PutAsJsonAsync($"/api/admin/imputaciones/{id}/rectificacion", new { horas = 0 }), 204);
        await Expect(await admin.PutAsJsonAsync($"/api/admin/imputaciones/{id}/rectificacion", new { horas = 0.3 }), 400);
    }

    [Fact]
    public async Task Admin_impersonando_imputa_como_el_usuario_y_queda_auditado()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await Expect(await app.As(Admin, impersonate: Usuario).PostAsJsonAsync("/api/imputaciones", new { proyectoId = p, fecha = Lunes, horas = 2 }), 201);

        var imps = await Expect(await app.As(Admin).GetAsync("/api/admin/imputaciones"), 200);
        Assert.Equal(Usuario, imps.GetProperty("items")[0].GetProperty("usuarioEmail").GetString());

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HorasProyecto.Api.Data.HorasDbContext>();
        var audit = db.Auditoria.Single(a => a.Entidad == "imputacion" && a.Accion == "crear");
        Assert.Equal(Admin, audit.Usuario);
        Assert.Equal(Usuario, audit.Impersonando);
    }

    [Fact]
    public async Task Contexto_da_horas_de_semana_mes_y_total()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await app.ImputarAsync(Usuario, p, new DateOnly(2026, 11, 2), 1);  // noviembre, otra semana
        await app.ImputarAsync(Usuario, p, Lunes, 2);                      // esta semana, noviembre
        await app.ImputarAsync(Usuario, p, Hoy, 4);                        // esta semana, diciembre

        var ctx = await Expect(await app.As(Usuario).GetAsync($"/api/imputaciones/contexto?proyectoId={p}&fecha={Hoy:yyyy-MM-dd}"), 200);
        Assert.Equal(6, ctx.GetProperty("horasSemana").GetDouble());
        Assert.Equal(4, ctx.GetProperty("horasMes").GetDouble());
        Assert.Equal(7, ctx.GetProperty("horasTotal").GetDouble());
    }

    [Fact]
    public async Task Resumen_anual_por_meses_y_por_semanas_ISO()
    {
        using var app = new TestApp();
        var p = await app.CrearPersonalAsync(Usuario);
        await app.ImputarAsync(Usuario, p, Lunes, 2);
        await app.ImputarAsync(Usuario, p, Hoy, 3);
        var user = app.As(Usuario);

        var meses = await Expect(await user.GetAsync("/api/imputaciones/anual?anio=2026&agrupacion=mes"), 200);
        Assert.Equal(12, meses.GetProperty("periodos").GetArrayLength());
        Assert.Equal(2, meses.GetProperty("totales")[10].GetDouble()); // noviembre
        Assert.Equal(3, meses.GetProperty("totales")[11].GetDouble()); // diciembre

        var semanas = await Expect(await user.GetAsync("/api/imputaciones/anual?anio=2026&agrupacion=semana"), 200);
        Assert.Equal(53, semanas.GetProperty("periodos").GetArrayLength());
        Assert.Equal(5, semanas.GetProperty("totales")[48].GetDouble()); // semana 49: 30/11 – 06/12
    }

    [Fact]
    public async Task Informes_por_proyecto_persona_y_detalle()
    {
        using var app = new TestApp();
        var g = await app.CrearGeneralAsync("G1", Lunes, null, Usuario, Otro);
        await app.ImputarAsync(Usuario, g, Lunes, 3);
        await app.ImputarAsync(Otro, g, Lunes, 5);
        var admin = app.As(Admin);

        var porProyecto = await Expect(await admin.GetAsync("/api/admin/informes/horas?agrupar=proyecto"), 200);
        var fila = porProyecto.GetProperty("items")[0];
        Assert.Equal(8, fila.GetProperty("horas").GetDouble());
        Assert.Equal(2, fila.GetProperty("usuarios").GetInt32());

        var detalle = await Expect(await admin.GetAsync($"/api/admin/informes/horas?agrupar=detalle&proyectoId={g}&sort=horas&dir=desc"), 200);
        Assert.Equal(Otro, detalle.GetProperty("items")[0].GetProperty("usuarioEmail").GetString());

        var xlsx = await admin.GetAsync("/api/admin/informes/horas?agrupar=usuario&format=xlsx");
        await Expect(xlsx, 200);
        var bytes = await xlsx.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', bytes[0]); // ZIP (xlsx)
        Assert.Equal((byte)'K', bytes[1]);
    }
}
