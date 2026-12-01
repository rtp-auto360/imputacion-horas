using System.Net.Http.Json;

namespace HorasProyecto.Tests;

public class AuthTests
{
    [Fact]
    public async Task Sin_token_devuelve_401()
    {
        using var app = new TestApp();
        var r = await app.CreateClient().GetAsync("/api/auth/me");
        await TestApp.Expect(r, 401);
    }

    [Fact]
    public async Task Admin_se_identifica_aunque_el_email_de_la_intranet_tenga_mayusculas()
    {
        using var app = new TestApp();
        var me = await TestApp.Expect(await app.As(TestApp.Admin).GetAsync("/api/auth/me"), 200);
        Assert.Equal("admin", me.GetProperty("usuario").GetProperty("rol").GetString());
        Assert.Equal("Ana Admin", me.GetProperty("usuario").GetProperty("nombre").GetString());
        Assert.False(me.GetProperty("impersonando").GetBoolean());
    }

    [Fact]
    public async Task Usuario_tiene_rol_usuario()
    {
        using var app = new TestApp();
        var me = await TestApp.Expect(await app.As(TestApp.Usuario).GetAsync("/api/auth/me"), 200);
        Assert.Equal("usuario", me.GetProperty("usuario").GetProperty("rol").GetString());
    }

    [Theory]
    [InlineData(TestApp.SinRol)]
    [InlineData(TestApp.Inactivo)]
    [InlineData("desconocido@berocam.es")]
    public async Task Sin_rol_inactivo_o_desconocido_devuelve_403(string email)
    {
        using var app = new TestApp();
        await TestApp.Expect(await app.As(email).GetAsync("/api/auth/me"), 403);
    }

    [Fact]
    public async Task Usuario_no_accede_a_endpoints_de_admin()
    {
        using var app = new TestApp();
        var user = app.As(TestApp.Usuario);
        await TestApp.Expect(await user.GetAsync("/api/usuarios"), 403);
        await TestApp.Expect(await user.GetAsync("/api/admin/imputaciones"), 403);
        await TestApp.Expect(await user.GetAsync("/api/configuracion"), 403);
    }

    [Fact]
    public async Task Admin_impersona_y_pasa_a_tener_el_rol_del_usuario()
    {
        using var app = new TestApp();
        var client = app.As(TestApp.Admin, impersonate: TestApp.Usuario);
        var me = await TestApp.Expect(await client.GetAsync("/api/auth/me"), 200);
        Assert.True(me.GetProperty("impersonando").GetBoolean());
        Assert.Equal(TestApp.Usuario, me.GetProperty("usuario").GetProperty("email").GetString());
        Assert.Equal(TestApp.Admin, me.GetProperty("usuarioReal").GetProperty("email").GetString());
        // Mientras impersona, ve lo que vería el usuario: sin administración.
        await TestApp.Expect(await client.GetAsync("/api/admin/imputaciones"), 403);
    }

    [Fact]
    public async Task Usuario_no_puede_impersonar()
    {
        using var app = new TestApp();
        await TestApp.Expect(await app.As(TestApp.Usuario, impersonate: TestApp.Admin).GetAsync("/api/auth/me"), 403);
    }

    [Fact]
    public async Task No_se_puede_impersonar_a_quien_no_tiene_acceso()
    {
        using var app = new TestApp();
        await TestApp.Expect(await app.As(TestApp.Admin, impersonate: TestApp.SinRol).GetAsync("/api/auth/me"), 400);
    }

    [Fact]
    public async Task Login_de_desarrollo_no_existe_fuera_de_Development()
    {
        using var app = new TestApp();
        var r = await app.CreateClient().PostAsJsonAsync("/api/auth/dev-login", new { email = TestApp.Admin });
        await TestApp.Expect(r, 404);
    }

    [Fact]
    public async Task Login_con_token_de_Microsoft_mal_formado_devuelve_401()
    {
        using var app = new TestApp();
        var r = await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { idToken = "no-es-un-jwt" });
        await TestApp.Expect(r, 401);
    }
}
