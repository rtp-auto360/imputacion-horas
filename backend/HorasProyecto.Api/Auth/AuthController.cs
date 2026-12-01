using HorasProyecto.Api.Common;
using HorasProyecto.Api.Intranet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Auth;

public sealed record LoginRequest(string IdToken);

public sealed record DevLoginRequest(string Email);

public sealed record UserInfo(string Email, string? Nombre, string Rol);

public sealed record SessionResponse(UserInfo Usuario, UserInfo? UsuarioReal, bool Impersonando);

public sealed record LoginResponse(string AccessToken, DateTime ExpiresAt, SessionResponse Sesion);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    EntraTokenValidator entra,
    IntranetDirectory directory,
    AppTokenService tokens,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>Canjea el id_token de Microsoft por el JWT de la aplicación.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<LoginResponse> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var claims = await entra.ValidateAsync(request.IdToken, ct);
        var email = EntraTokenValidator.ExtractEmail(claims)
            ?? throw new ApiException(StatusCodes.Status401Unauthorized, "El token de Microsoft no contiene un email reconocible.");

        var user = await directory.FindUserAsync(email, ct);
        if (user is null)
        {
            throw ApiException.Forbidden("Tu cuenta no está dada de alta en la Intranet de Berocam.");
        }
        if (!user.Activo)
        {
            throw ApiException.Forbidden("Tu cuenta está desactivada en la Intranet. Contacta con un administrador.");
        }
        if (user.Rol is null)
        {
            throw ApiException.Forbidden("No tienes permiso para usar Horas por proyecto. Pide a un administrador el rol imputacion-horas-usuario.");
        }

        logger.LogInformation("Inicio de sesión de {Email} ({Rol}).", user.Email, user.Rol);
        var (token, expires) = tokens.Create(user.Email, user.Nombre);
        var info = ToInfo(user.Email, user.Nombre, user.Rol.Value);
        return new LoginResponse(token, expires, new SessionResponse(info, null, false));
    }

    /// <summary>
    /// SOLO DESARROLLO: inicia sesión con un email sin pasar por Microsoft. Requiere entorno
    /// Development y Auth:DevLogin = true; en cualquier otro caso responde 404.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("dev-login")]
    public async Task<IActionResult> DevLogin(
        [FromBody] DevLoginRequest request,
        [FromServices] IWebHostEnvironment env,
        [FromServices] IConfiguration configuration,
        CancellationToken ct)
    {
        if (!env.IsDevelopment() || !configuration.GetValue<bool>("Auth:DevLogin"))
        {
            return NotFound();
        }

        var user = await directory.FindUserAsync(request.Email, ct);
        if (user is null || !user.Autorizado)
        {
            throw ApiException.Forbidden("Ese usuario no tiene acceso a Horas por proyecto en la Intranet.");
        }

        logger.LogWarning("Login de DESARROLLO como {Email}.", user.Email);
        var (token, expires) = tokens.Create(user.Email, user.Nombre);
        return Ok(new LoginResponse(token, expires, new SessionResponse(ToInfo(user.Email, user.Nombre, user.Rol!.Value), null, false)));
    }

    /// <summary>Indica al front si debe ofrecer el login de desarrollo.</summary>
    [AllowAnonymous]
    [HttpGet("dev-login")]
    public IActionResult DevLoginEnabled([FromServices] IWebHostEnvironment env, [FromServices] IConfiguration configuration) =>
        env.IsDevelopment() && configuration.GetValue<bool>("Auth:DevLogin") ? Ok(new { enabled = true }) : NotFound();

    /// <summary>Sesión actual, teniendo en cuenta la impersonación.</summary>
    [Authorize]
    [HttpGet("me")]
    public SessionResponse Me([FromServices] CurrentUser current)
    {
        var efectivo = ToInfo(current.Email, current.Nombre, current.Rol);
        var real = current.IsImpersonating ? ToInfo(current.RealEmail, current.RealNombre, current.RealRol) : null;
        return new SessionResponse(efectivo, real, current.IsImpersonating);
    }

    private static UserInfo ToInfo(string email, string? nombre, Rol rol) =>
        new(email, nombre, rol == Rol.Admin ? Roles.Admin : Roles.Usuario);
}
