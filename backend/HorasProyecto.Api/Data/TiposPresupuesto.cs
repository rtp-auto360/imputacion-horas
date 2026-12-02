namespace HorasProyecto.Api.Data;

/// <summary>Tipo de presupuesto de un proyecto general. Se guarda como una letra.</summary>
public static class TiposPresupuesto
{
    public const string Cerrado = "C";
    public const string Anual = "A";
    public const string Semanal = "S";
    public const string Mensual = "M";
    public const string PorDefecto = Cerrado;

    /// <summary>Leyenda en el mismo orden que la pide negocio: C, A, S, M.</summary>
    public static readonly IReadOnlyDictionary<string, string> Descripciones = new Dictionary<string, string>
    {
        [Cerrado] = "Presupuesto cerrado",
        [Anual] = "Presupuesto anual",
        [Semanal] = "Presupuesto semanal",
        [Mensual] = "Presupuesto mensual",
    };

    public static bool EsValido(string? tipo) => tipo is not null && Descripciones.ContainsKey(tipo);
}
