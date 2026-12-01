using System.Globalization;

namespace HorasProyecto.Api.Common;

/// <summary>
/// Fechas de negocio. "Hoy" es el día en hora peninsular española, independientemente
/// de la zona horaria del servidor. Las semanas van de lunes a domingo (ISO 8601).
/// </summary>
public sealed class Calendario(TimeProvider time)
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
    public static readonly CultureInfo Es = new("es-ES");

    public DateOnly Hoy => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Madrid).DateTime);

    public static DateOnly InicioSemana(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    public static DateOnly FinSemana(DateOnly d) => InicioSemana(d).AddDays(6);
    public static DateOnly InicioMes(DateOnly d) => new(d.Year, d.Month, 1);
    public static DateOnly FinMes(DateOnly d) => InicioMes(d).AddMonths(1).AddDays(-1);
    public static bool EsFinDeSemana(DateOnly d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public static string Texto(DateOnly d) => d.ToString("dd/MM/yyyy", Es);
    public static string Texto(double horas) => horas.ToString("0.#", Es);

    /// <summary>Horas en fracciones de 0,5.</summary>
    public static bool EsMultiploDeMedia(double horas) => Math.Abs(horas * 2 - Math.Round(horas * 2)) < 1e-9;
}
