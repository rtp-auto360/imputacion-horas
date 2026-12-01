using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorasProyecto.Api.Importacion;

[ApiController]
[Route("api/admin/importacion")]
[Authorize(Roles = Roles.Admin)]
public sealed class ImportacionController(ImportacionService service) : ControllerBase
{
    /// <summary>
    /// Importa proyectos generales y asignaciones desde un .xlsx (campo de formulario "archivo").
    /// Sin ?aplicar=true solo simula y devuelve lo que haría.
    /// </summary>
    [HttpPost("proyectos")]
    [RequestSizeLimit(ImportacionService.MaxBytes + 64 * 1024)]
    public async Task<ResultadoImportacion> Proyectos(IFormFile? archivo, [FromQuery] bool aplicar, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0)
        {
            throw ApiException.BadRequest("Adjunta un archivo Excel (.xlsx).");
        }
        if (archivo.Length > ImportacionService.MaxBytes)
        {
            throw ApiException.BadRequest("El archivo supera 5 MB.");
        }

        await using var stream = archivo.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, ct);
        memory.Position = 0;
        return await service.ImportarAsync(memory, aplicar, ct);
    }
}
