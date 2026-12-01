using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Intranet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Configuracion;

public sealed record ConfiguracionResponse(
    string? IntranetDbPath,
    string IntranetDbPathRespaldo,
    double MaxHorasDia,
    bool PermitirFinDeSemana,
    IntranetDbCheck EstadoIntranet);

public sealed record ConfiguracionRequest(string? IntranetDbPath, double MaxHorasDia, bool PermitirFinDeSemana);

public sealed record ProbarRutaRequest(string? Path);

/// <summary>Reglas de imputación visibles para cualquier usuario (el front valida con ellas).</summary>
public sealed record ReglasImputacion(double MaxHorasDia, bool PermitirFinDeSemana);

[ApiController]
[Route("api/configuracion")]
[Authorize]
public sealed class ConfiguracionController(ConfiguracionService config, IntranetDirectory directory) : ControllerBase
{
    [HttpGet("reglas")]
    public async Task<ReglasImputacion> Reglas(CancellationToken ct)
    {
        var ajustes = await config.GetAsync(ct);
        return new ReglasImputacion(ajustes.MaxHorasDia, ajustes.PermitirFinDeSemana);
    }

    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ConfiguracionResponse> Get(CancellationToken ct)
    {
        var ajustes = await config.GetAsync(ct);
        var estado = await directory.CheckAsync(ajustes.IntranetDbPath ?? directory.FallbackPath, ct);
        return new ConfiguracionResponse(
            ajustes.IntranetDbPath, directory.FallbackPath, ajustes.MaxHorasDia, ajustes.PermitirFinDeSemana, estado);
    }

    [HttpPut]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ConfiguracionResponse> Save([FromBody] ConfiguracionRequest request, CancellationToken ct)
    {
        var path = string.IsNullOrWhiteSpace(request.IntranetDbPath) ? null : request.IntranetDbPath.Trim();
        if (path is not null)
        {
            var check = await directory.CheckAsync(path, ct);
            if (!check.Ok)
            {
                throw Common.ApiException.BadRequest($"No se guarda la ruta de la Intranet: {check.Mensaje}");
            }
        }

        await config.SaveAsync(new AjustesApp(path, request.MaxHorasDia, request.PermitirFinDeSemana), ct);
        directory.SetConfiguredPath(path);
        return await Get(ct);
    }

    [HttpPost("probar-intranet")]
    [Authorize(Roles = Roles.Admin)]
    public Task<IntranetDbCheck> Probar([FromBody] ProbarRutaRequest request, CancellationToken ct) =>
        directory.CheckAsync(request.Path, ct);
}
