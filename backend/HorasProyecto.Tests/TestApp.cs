using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HorasProyecto.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace HorasProyecto.Tests;

/// <summary>
/// API real en memoria con BD propia temporal, una intranet.db de prueba generada al vuelo
/// y un reloj fijo (martes 01/12/2026, 10:00 en Madrid). Cada test crea la suya: aislamiento total.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    public const string Admin = "admin@berocam.es";
    public const string Usuario = "usuario@berocam.es";
    public const string Otro = "otro@berocam.es";
    public const string SinRol = "sinrol@berocam.es";
    public const string Inactivo = "inactivo@berocam.es";

    public static readonly DateOnly Hoy = new(2026, 12, 1); // martes
    public static readonly DateOnly Lunes = new(2026, 11, 30);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "horas-tests", Guid.NewGuid().ToString("N"));

    public FakeTimeProvider Clock { get; }

    /// <param name="utcNow">Hora inicial del reloj (por defecto 01/12/2026 09:00 UTC). FakeTimeProvider no permite retroceder.</param>
    public TestApp(DateTimeOffset? utcNow = null)
    {
        Clock = new FakeTimeProvider(utcNow ?? new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        Directory.CreateDirectory(_dir);
        CreateIntranetDb(IntranetPath);
    }

    private string HorasConnectionString => $"Data Source={Path.Combine(_dir, "horas.db")}";

    public string IntranetPath => Path.Combine(_dir, "intranet.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Horas", HorasConnectionString);
        builder.UseSetting("Intranet:FallbackDbPath", IntranetPath);
        builder.UseSetting("Jwt:Key", "clave-de-pruebas-de-horas-por-proyecto-0123456789");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    /// <summary>Cliente autenticado como <paramref name="email"/> (opcionalmente impersonando).</summary>
    public HttpClient As(string email, string? impersonate = null)
    {
        var client = CreateClient();
        var token = Services.GetRequiredService<AppTokenService>().Create(email, null).Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (impersonate is not null)
        {
            client.DefaultRequestHeaders.Add(CurrentUserMiddleware.ImpersonateHeader, impersonate);
        }
        return client;
    }

    // ---------- Atajos de datos ----------

    public async Task<int> CrearGeneralAsync(string codigo, DateOnly desde, DateOnly? hasta = null, params string[] asignados)
    {
        var admin = As(Admin);
        var r = await admin.PostAsJsonAsync("/api/admin/proyectos/generales",
            new { codigo, nombre = $"Proyecto {codigo}", fechaDesde = desde, fechaHasta = hasta });
        await Expect(r, 201);
        var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        if (asignados.Length > 0)
        {
            await Expect(await admin.PutAsJsonAsync($"/api/admin/asignaciones/proyecto/{id}", new { usuarios = asignados }), 200);
        }
        return id;
    }

    public async Task<int> CrearPersonalAsync(string email, string nombre = "Personal")
    {
        var r = await As(email).PostAsJsonAsync("/api/proyectos", new { nombre });
        await Expect(r, 201);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    public async Task<int> ImputarAsync(string email, int proyectoId, DateOnly fecha, double horas)
    {
        var r = await As(email).PostAsJsonAsync("/api/imputaciones", new { proyectoId, fecha, horas });
        await Expect(r, 201);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    /// <summary>Comprueba el código HTTP; si falla, muestra el cuerpo (mensaje de la API) en el error.</summary>
    public static async Task<JsonElement> Expect(HttpResponseMessage response, int status)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == status, $"Esperado {status}, recibido {(int)response.StatusCode}: {body}");
        return string.IsNullOrEmpty(body) || !(response.Content.Headers.ContentType?.MediaType?.Contains("json") ?? false)
            ? default
            : JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<string> Detail(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString() ?? "";

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // Solo el pool de esta BD: ClearAllPools cerraría conexiones de otras pruebas que corren en paralelo.
        SqliteConnection.ClearPool(new SqliteConnection(HorasConnectionString));
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* el SO lo limpiará */ }
    }

    /// <summary>BD con el mismo esquema (mínimo) que la de IntranetBerocam.</summary>
    private static void CreateIntranetDb(string path)
    {
        using var conn = new SqliteConnection($"Data Source={path};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE usuarios (usuario_id INTEGER PRIMARY KEY AUTOINCREMENT, usuario TEXT NOT NULL, nombre TEXT NULL,
              tipo_id INTEGER NOT NULL, fecha_alta TEXT NOT NULL, activo INTEGER NOT NULL);
            CREATE TABLE roles_app (rol_app_id INTEGER PRIMARY KEY AUTOINCREMENT, rol TEXT NOT NULL);
            CREATE TABLE usuarios_rol (usuario_id INTEGER NOT NULL, rol_app_id INTEGER NOT NULL, PRIMARY KEY (usuario_id, rol_app_id));
            INSERT INTO roles_app (rol_app_id, rol) VALUES (1, 'imputacion-horas-usuario'), (2, 'imputacion-horas-admin'), (3, 'otra-app');
            INSERT INTO usuarios (usuario_id, usuario, nombre, tipo_id, fecha_alta, activo) VALUES
              (1, 'Admin@Berocam.es', 'Ana Admin', 1, '2026-01-01', 1),
              (2, 'usuario@berocam.es', 'Úrsula Usuaria', 3, '2026-01-01', 1),
              (3, 'otro@berocam.es', 'Óscar Otro', 3, '2026-01-01', 1),
              (4, 'sinrol@berocam.es', 'Sin Rol', 3, '2026-01-01', 1),
              (5, 'inactivo@berocam.es', 'Ina Activo', 3, '2026-01-01', 0);
            INSERT INTO usuarios_rol VALUES (1, 2), (1, 1), (2, 1), (3, 1), (4, 3), (5, 1);
            """;
        cmd.ExecuteNonQuery();
    }
}
