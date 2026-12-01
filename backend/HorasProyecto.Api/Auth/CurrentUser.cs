using System.Security.Claims;
using HorasProyecto.Api.Common;
using HorasProyecto.Api.Intranet;

namespace HorasProyecto.Api.Auth;

public static class Roles
{
    /// <summary>Nombre del rol en los claims (para [Authorize(Roles = Roles.Admin)]).</summary>
    public const string Admin = "admin";
    public const string Usuario = "usuario";
}

/// <summary>
/// Usuario de la petición en curso (scoped). Email/Nombre/Rol son los efectivos: si un admin
/// impersona, son los del usuario impersonado. Real* es siempre quien ha iniciado sesión.
/// </summary>
public sealed class CurrentUser
{
    public bool IsAuthenticated { get; private set; }
    public string Email { get; private set; } = "";
    public string? Nombre { get; private set; }
    public Rol Rol { get; private set; }
    public string RealEmail { get; private set; } = "";
    public string? RealNombre { get; private set; }
    public Rol RealRol { get; private set; }

    public bool IsAdmin => IsAuthenticated && Rol == Rol.Admin;
    public bool IsImpersonating => IsAuthenticated && Email != RealEmail;
    public string DisplayName => Nombre ?? Email;

    internal void Set(IntranetUser real, IntranetUser efectivo)
    {
        IsAuthenticated = true;
        RealEmail = real.Email;
        RealNombre = real.Nombre;
        RealRol = real.Rol!.Value;
        Email = efectivo.Email;
        Nombre = efectivo.Nombre;
        Rol = efectivo.Rol!.Value;
    }
}

/// <summary>
/// Tras validar el JWT: comprueba en la Intranet que el usuario sigue autorizado, aplica la
/// impersonación (cabecera X-Impersonate-User, solo admins) y añade el claim de rol efectivo.
/// </summary>
public sealed class CurrentUserMiddleware(RequestDelegate next, ILogger<CurrentUserMiddleware> logger)
{
    public const string ImpersonateHeader = "X-Impersonate-User";

    public async Task InvokeAsync(HttpContext context, IntranetDirectory directory, CurrentUser current)
    {
        var email = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue("sub") : null;
        if (string.IsNullOrWhiteSpace(email))
        {
            await next(context);
            return;
        }

        try
        {
            var real = await directory.FindUserAsync(email, context.RequestAborted);
            if (real is null || !real.Autorizado)
            {
                throw ApiException.Forbidden("Tu cuenta ya no tiene acceso a Horas por proyecto.");
            }

            var efectivo = real;
            var impersonate = context.Request.Headers[ImpersonateHeader].ToString();
            if (!string.IsNullOrWhiteSpace(impersonate)
                && !string.Equals(impersonate.Trim(), real.Email, StringComparison.OrdinalIgnoreCase))
            {
                if (real.Rol != Rol.Admin)
                {
                    throw ApiException.Forbidden("Solo un administrador puede ver la aplicación como otro usuario.");
                }

                var target = await directory.FindUserAsync(impersonate, context.RequestAborted);
                if (target is null || !target.Autorizado)
                {
                    throw ApiException.BadRequest("El usuario a impersonar no existe o no tiene acceso a la aplicación.");
                }
                efectivo = target;
            }

            current.Set(real, efectivo);
            context.User.AddIdentity(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, efectivo.Rol == Rol.Admin ? Roles.Admin : Roles.Usuario)],
                authenticationType: "intranet"));
        }
        catch (ApiException ex)
        {
            if (ex.StatusCode >= 500)
            {
                logger.LogError("{Message}", ex.Message);
            }
            context.Response.StatusCode = ex.StatusCode;
            await context.Response.WriteAsJsonAsync(new ApiError(ex.Message), context.RequestAborted);
            return;
        }

        await next(context);
    }
}
