using System.Globalization;
using HorasProyecto.Api.Auditing;
using HorasProyecto.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HorasProyecto.Api.Configuracion;

public static class ClavesConfiguracion
{
    public const string IntranetDbPath = "IntranetDbPath";
    public const string MaxHorasDia = "MaxHorasDia";
    public const string PermitirFinDeSemana = "PermitirFinDeSemana";
}

public sealed record AjustesApp(string? IntranetDbPath, double MaxHorasDia, bool PermitirFinDeSemana);

public sealed class ConfiguracionService(HorasDbContext db, AuditService audit)
{
    public const double MaxHorasDiaPorDefecto = 8;

    public async Task<AjustesApp> GetAsync(CancellationToken ct)
    {
        var valores = await db.Configuracion.AsNoTracking().ToDictionaryAsync(c => c.Clave, c => c.Valor, ct);

        valores.TryGetValue(ClavesConfiguracion.IntranetDbPath, out var path);
        var max = valores.TryGetValue(ClavesConfiguracion.MaxHorasDia, out var maxText)
            && double.TryParse(maxText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : MaxHorasDiaPorDefecto;
        var finde = valores.TryGetValue(ClavesConfiguracion.PermitirFinDeSemana, out var findeText)
            && bool.TryParse(findeText, out var findeParsed)
            && findeParsed;

        return new AjustesApp(string.IsNullOrWhiteSpace(path) ? null : path, max, finde);
    }

    public async Task SaveAsync(AjustesApp ajustes, CancellationToken ct)
    {
        if (ajustes.MaxHorasDia <= 0 || ajustes.MaxHorasDia > 24 || ajustes.MaxHorasDia % 0.5 != 0)
        {
            throw Common.ApiException.BadRequest("El máximo de horas por día debe estar entre 0,5 y 24, en fracciones de 0,5.");
        }

        var antes = await GetAsync(ct);
        await SetAsync(ClavesConfiguracion.IntranetDbPath, ajustes.IntranetDbPath?.Trim() ?? "", ct);
        await SetAsync(ClavesConfiguracion.MaxHorasDia, ajustes.MaxHorasDia.ToString(CultureInfo.InvariantCulture), ct);
        await SetAsync(ClavesConfiguracion.PermitirFinDeSemana, ajustes.PermitirFinDeSemana.ToString(), ct);
        audit.Add("configuracion", null, "modificar", antes, ajustes);
        await db.SaveChangesAsync(ct);
    }

    private async Task SetAsync(string clave, string valor, CancellationToken ct)
    {
        var item = await db.Configuracion.FindAsync([clave], ct);
        if (item is null)
        {
            db.Configuracion.Add(new ConfiguracionItem { Clave = clave, Valor = valor });
        }
        else
        {
            item.Valor = valor;
        }
    }
}
