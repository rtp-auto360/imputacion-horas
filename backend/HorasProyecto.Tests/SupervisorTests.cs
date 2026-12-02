using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using System.Text.Json;
using static HorasProyecto.Tests.TestApp;

namespace HorasProyecto.Tests;

public class SupervisorTests
{
    private static async Task<JsonElement> General(TestApp app, int id) =>
        (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/generales"), 200))
            .GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);

    private static Task<HttpResponseMessage> Modificar(TestApp app, int id, string? supervisorEmail) =>
        app.As(Admin).PutAsJsonAsync($"/api/admin/proyectos/{id}",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, supervisorEmail });

    [Fact]
    public async Task Sin_supervisor_por_defecto()
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("G1", Hoy);
        Assert.Equal(JsonValueKind.Null, (await General(app, id)).GetProperty("supervisorEmail").ValueKind);
    }

    [Fact]
    public async Task Se_asigna_con_el_nombre_de_la_Intranet_y_se_puede_quitar()
    {
        using var app = new TestApp();
        var r = await app.As(Admin).PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo = "G1", nombre = "X", fechaDesde = Hoy, supervisorEmail = "USUARIO@berocam.es" });
        var id = (await Expect(r, 201)).GetProperty("id").GetInt32();
        var p = await General(app, id);
        Assert.Equal(Usuario, p.GetProperty("supervisorEmail").GetString());
        Assert.Equal("Úrsula Usuaria", p.GetProperty("supervisorNombre").GetString());

        await Expect(await Modificar(app, id, Otro), 204);
        Assert.Equal(Otro, (await General(app, id)).GetProperty("supervisorEmail").GetString());

        await Expect(await Modificar(app, id, null), 204); // null = no tocar
        Assert.Equal(Otro, (await General(app, id)).GetProperty("supervisorEmail").GetString());

        await Expect(await Modificar(app, id, ""), 204);   // "" = quitar
        Assert.Equal(JsonValueKind.Null, (await General(app, id)).GetProperty("supervisorEmail").ValueKind);
    }

    [Theory]
    [InlineData(SinRol)]
    [InlineData(Inactivo)]
    [InlineData("noexiste@berocam.es")]
    public async Task Debe_tener_acceso_a_la_aplicacion(string email)
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("G1", Hoy);
        await Expect(await Modificar(app, id, email), 400);
    }

    [Fact]
    public async Task Los_personales_no_tienen_supervisor()
    {
        using var app = new TestApp();
        await Expect(await app.As(Usuario).PostAsJsonAsync("/api/proyectos", new { nombre = "Mío", supervisorEmail = Otro }), 201);
        var p = (await Expect(await app.As(Admin).GetAsync("/api/admin/proyectos/personales"), 200)).GetProperty("items")[0];
        Assert.Equal(JsonValueKind.Null, p.GetProperty("supervisorEmail").ValueKind);
    }

    [Fact]
    public async Task Queda_en_la_auditoria()
    {
        using var app = new TestApp();
        var id = await app.CrearGeneralAsync("G1", Hoy);
        await Expect(await Modificar(app, id, Usuario), 204);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HorasProyecto.Api.Data.HorasDbContext>();
        var ultima = db.Auditoria.Where(a => a.Entidad == "proyecto" && a.Accion == "modificar").OrderByDescending(a => a.Id).First();
        Assert.Contains(Usuario, ultima.Despues);
    }
}
