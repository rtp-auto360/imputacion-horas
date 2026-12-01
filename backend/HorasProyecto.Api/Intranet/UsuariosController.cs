using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Intranet;

public sealed record UsuarioRow(string Email, string? Nombre, string Rol);

/// <summary>Usuarios de la Intranet con acceso a la aplicación (para selectores, asignaciones e impersonación).</summary>
[ApiController]
[Route("api/usuarios")]
[Authorize(Roles = Roles.Admin)]
public sealed class UsuariosController(IntranetDirectory directory) : ControllerBase
{
    private static readonly TableColumn<UsuarioRow>[] Columns =
    [
        new("nombre", "Nombre", u => u.Nombre),
        new("email", "Email", u => u.Email),
        new("rol", "Rol", u => u.Rol),
    ];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var users = await directory.ListAuthorizedUsersAsync(ct);
        var rows = users.Select(u => new UsuarioRow(u.Email, u.Nombre, u.Rol == Rol.Admin ? "Administrador" : "Usuario"));
        return TableEngine.Respond(Request, rows, Columns, "Usuarios");
    }
}
