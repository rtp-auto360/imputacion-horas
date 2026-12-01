using Microsoft.AspNetCore.Hosting;

namespace HorasProyecto.Tests;

/// <summary>
/// La API sirve el frontend compilado desde wwwroot (un único sitio IIS). Regresión: la ruta comodín
/// del SPA no debe tragarse los archivos estáticos ni las rutas /api inexistentes.
/// </summary>
public sealed class SpaHostingTests : IDisposable
{
    private readonly string _webRoot = Path.Combine(Path.GetTempPath(), "horas-tests", "www-" + Guid.NewGuid().ToString("N"));

    public SpaHostingTests()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), "<!doctype html><title>SPA</title>");
        File.WriteAllText(Path.Combine(_webRoot, "assets", "app.js"), "console.log(1)");
        File.WriteAllText(Path.Combine(_webRoot, "berocam_logo.svg"), "<svg/>");
    }

    private HttpClient Client(TestApp app) =>
        app.WithWebHostBuilder(b => b.UseWebRoot(_webRoot)).CreateClient();

    [Theory]
    [InlineData("/assets/app.js", "text/javascript")]
    [InlineData("/berocam_logo.svg", "image/svg+xml")]
    public async Task Sirve_los_estaticos_con_su_tipo(string path, string contentType)
    {
        using var app = new TestApp();
        var r = await Client(app).GetAsync(path);
        await TestApp.Expect(r, 200);
        Assert.Equal(contentType, r.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/mis-horas")]
    [InlineData("/admin/configuracion")]
    public async Task Rutas_del_SPA_devuelven_index(string path)
    {
        using var app = new TestApp();
        var r = await Client(app).GetAsync(path);
        await TestApp.Expect(r, 200);
        Assert.Contains("<title>SPA</title>", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Api_inexistente_devuelve_404_y_no_index()
    {
        using var app = new TestApp();
        var r = await Client(app).GetAsync("/api/no-existe");
        await TestApp.Expect(r, 404);
    }

    public void Dispose()
    {
        try { Directory.Delete(_webRoot, recursive: true); } catch (IOException) { }
    }
}
