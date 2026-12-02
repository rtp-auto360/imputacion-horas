using System.Text;
using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Configuracion;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Imputaciones;
using HorasProyecto.Api.Intranet;
using HorasProyecto.Api.Proyectos;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options => options.Filters.Add<ApiExceptionFilter>());
builder.Services.AddMemoryCache();

builder.Services.Configure<AzureAdOptions>(builder.Configuration.GetSection(AzureAdOptions.SectionName));
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<IntranetOptions>(builder.Configuration.GetSection(IntranetOptions.SectionName));

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || Encoding.UTF8.GetByteCount(jwt.Key) < 32)
{
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");
}

var dbPath = ResolveSqlitePath(builder);
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
builder.Services.AddDbContext<HorasDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddSingleton<EntraTokenValidator>();
builder.Services.AddSingleton<AppTokenService>();
builder.Services.AddSingleton<IntranetDirectory>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<ConfiguracionService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Calendario>();
builder.Services.AddScoped<ProyectosService>();
builder.Services.AddScoped<ImputacionesService>();
builder.Services.AddScoped<HorasProyecto.Api.Importacion.ImportacionService>();
builder.Services.AddScoped<HorasProyecto.Api.Exportacion.ReporteSemanalService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        };
    });
builder.Services.AddAuthorization();

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(origins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .WithExposedHeaders("Content-Disposition"));
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HorasDbContext>();
    await db.Database.MigrateAsync();
    var ajustes = await scope.ServiceProvider.GetRequiredService<ConfiguracionService>().GetAsync(CancellationToken.None);
    app.Services.GetRequiredService<IntranetDirectory>().SetConfiguredPath(ajustes.IntranetDbPath);
}

app.UseCors();

// En producción la API sirve también el frontend compilado (wwwroot), en un único sitio IIS.
// Los estáticos van ANTES de UseRouting: si el enrutado se resolviera primero, la ruta comodín del SPA
// capturaría /assets/*.js y /berocam_logo.svg y StaticFiles no los serviría (devolvería index.html).
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseMiddleware<CurrentUserMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
// Rutas del SPA; lo que empiece por api/ y no exista devuelve 404, no index.html.
app.MapFallbackToFile("{*path:regex(^(?!api/).*$)}", "index.html");

app.Run();

static string ResolveSqlitePath(WebApplicationBuilder builder)
{
    var cs = builder.Configuration.GetConnectionString("Horas") ?? "Data Source=data/horas.db";
    var source = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(cs).DataSource;
    return Path.IsPathRooted(source) ? source : Path.Combine(builder.Environment.ContentRootPath, source);
}

/// <summary>Visible para WebApplicationFactory en HorasProyecto.Tests.</summary>
public partial class Program;
