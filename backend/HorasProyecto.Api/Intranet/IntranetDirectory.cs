using HorasProyecto.Api.Common;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;

namespace HorasProyecto.Api.Intranet;

public enum Rol
{
    Usuario,
    Admin,
}

public static class RolesIntranet
{
    public const string Prefijo = "imputacion-horas";
    public const string Usuario = "imputacion-horas-usuario";
    public const string Admin = "imputacion-horas-admin";
}

/// <summary>Usuario de la Intranet. Rol es null si no tiene ningún rol imputacion-horas*.</summary>
public sealed record IntranetUser(string Email, string? Nombre, bool Activo, Rol? Rol)
{
    public bool Autorizado => Activo && Rol is not null;
}

public sealed record IntranetDbCheck(bool Ok, string Path, string Mensaje, int? Usuarios = null, int? UsuariosConRol = null);

public sealed class IntranetOptions
{
    public const string SectionName = "Intranet";
    public string FallbackDbPath { get; set; } = "";
}

/// <summary>
/// Acceso de solo lectura a la BD de usuarios de IntranetBerocam.
/// La ruta configurada por el admin (tabla configuracion) tiene prioridad; si no es válida se usa la de appsettings.
/// </summary>
public sealed class IntranetDirectory(
    Microsoft.Extensions.Options.IOptions<IntranetOptions> options,
    IMemoryCache cache,
    ILogger<IntranetDirectory> logger)
{
    private static readonly TimeSpan UserCacheTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PathCacheTtl = TimeSpan.FromSeconds(60);

    private readonly object _sync = new();
    private string? _configuredPath;
    private CancellationTokenSource _cacheReset = new();

    /// <summary>Se llama al arrancar y cada vez que el admin cambia la ruta.</summary>
    public void SetConfiguredPath(string? path)
    {
        lock (_sync)
        {
            _configuredPath = string.IsNullOrWhiteSpace(path) ? null : path.Trim();
            var old = _cacheReset;
            _cacheReset = new CancellationTokenSource();
            old.Cancel();
            old.Dispose();
        }
    }

    public string FallbackPath => options.Value.FallbackDbPath;

    public Task<IntranetUser?> FindUserAsync(string email, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return cache.GetOrCreateAsync(CacheKey("user:" + normalized), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = UserCacheTtl;
            entry.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_cacheReset.Token));
            return await QueryUserAsync(normalized, ct);
        });
    }

    /// <summary>Usuarios activos con algún rol imputacion-horas*, ordenados por nombre.</summary>
    public async Task<IReadOnlyList<IntranetUser>> ListAuthorizedUsersAsync(CancellationToken ct)
    {
        await using var conn = await OpenAsync(ResolvePath(), ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT lower(trim(u.usuario)), u.nombre, u.activo, group_concat(lower(r.rol), '|')
            FROM usuarios u
            JOIN usuarios_rol ur ON ur.usuario_id = u.usuario_id
            JOIN roles_app r ON r.rol_app_id = ur.rol_app_id
            WHERE lower(r.rol) LIKE $prefijo || '%' AND u.activo = 1
            GROUP BY u.usuario_id
            """;
        cmd.Parameters.AddWithValue("$prefijo", RolesIntranet.Prefijo);

        var result = new List<IntranetUser>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new IntranetUser(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetInt64(2) != 0,
                ParseRol(reader.IsDBNull(3) ? [] : reader.GetString(3).Split('|'))));
        }

        return result
            .OrderBy(u => u.Nombre ?? u.Email, StringComparer.Create(new System.Globalization.CultureInfo("es-ES"), true))
            .ToList();
    }

    /// <summary>Comprueba que una ruta apunta a una BD de la Intranet utilizable.</summary>
    public async Task<IntranetDbCheck> CheckAsync(string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new IntranetDbCheck(false, "", "No se ha indicado ninguna ruta.");
        }

        path = path.Trim();
        if (!File.Exists(path))
        {
            return new IntranetDbCheck(false, path, "El archivo no existe o no es accesible desde el servidor.");
        }

        try
        {
            await using var conn = await OpenAsync(path, ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                  (SELECT count(*) FROM usuarios),
                  (SELECT count(DISTINCT ur.usuario_id)
                     FROM usuarios_rol ur JOIN roles_app r ON r.rol_app_id = ur.rol_app_id
                    WHERE lower(r.rol) LIKE $prefijo || '%')
                """;
            cmd.Parameters.AddWithValue("$prefijo", RolesIntranet.Prefijo);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            var total = reader.GetInt32(0);
            var conRol = reader.GetInt32(1);
            return new IntranetDbCheck(true, path, "Conexión correcta.", total, conRol);
        }
        catch (SqliteException ex)
        {
            logger.LogWarning(ex, "La BD de la Intranet en {Path} no es válida.", path);
            return new IntranetDbCheck(false, path, $"No es una base de datos de la Intranet válida: {ex.Message}");
        }
    }

    private async Task<IntranetUser?> QueryUserAsync(string email, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ResolvePath(), ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT u.nombre, u.activo, lower(r.rol)
            FROM usuarios u
            LEFT JOIN usuarios_rol ur ON ur.usuario_id = u.usuario_id
            LEFT JOIN roles_app r ON r.rol_app_id = ur.rol_app_id
            WHERE lower(trim(u.usuario)) = $email
            """;
        cmd.Parameters.AddWithValue("$email", email);

        string? nombre = null;
        var activo = false;
        var found = false;
        var roles = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            found = true;
            nombre = reader.IsDBNull(0) ? null : reader.GetString(0);
            activo = reader.GetInt64(1) != 0;
            if (!reader.IsDBNull(2))
            {
                roles.Add(reader.GetString(2));
            }
        }

        return found ? new IntranetUser(email, nombre, activo, ParseRol(roles)) : null;
    }

    private static Rol? ParseRol(IEnumerable<string> roles)
    {
        Rol? result = null;
        foreach (var rol in roles.Select(r => r.Trim().ToLowerInvariant()))
        {
            if (rol == RolesIntranet.Admin)
            {
                return Rol.Admin;
            }
            // Cualquier otro rol que empiece por el prefijo da acceso como usuario.
            if (rol.StartsWith(RolesIntranet.Prefijo, StringComparison.Ordinal))
            {
                result = Rol.Usuario;
            }
        }
        return result;
    }

    /// <summary>Ruta válida a usar: la configurada si funciona, si no la de respaldo.</summary>
    private string ResolvePath()
    {
        return cache.GetOrCreate(CacheKey("path"), entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = PathCacheTtl;
            entry.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_cacheReset.Token));

            string? configured;
            lock (_sync)
            {
                configured = _configuredPath;
            }

            foreach (var candidate in new[] { configured, FallbackPath })
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }
                var check = CheckAsync(candidate, CancellationToken.None).GetAwaiter().GetResult();
                if (check.Ok)
                {
                    if (candidate != configured && configured is not null)
                    {
                        logger.LogWarning("Ruta de la Intranet configurada no válida ({Configured}); se usa la de respaldo.", configured);
                    }
                    return candidate;
                }
            }

            return null;
        }) ?? throw new ApiException(
            StatusCodes.Status503ServiceUnavailable,
            "No se puede acceder a la base de datos de usuarios de la Intranet. Revisa la configuración.");
    }

    private string CacheKey(string key) => "intranet:" + key;

    private static async Task<SqliteConnection> OpenAsync(string path, CancellationToken ct)
    {
        // Sin pooling para no retener el archivo abierto (la Intranet puede sustituirlo).
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        var conn = new SqliteConnection(cs);
        await conn.OpenAsync(ct);
        return conn;
    }
}
