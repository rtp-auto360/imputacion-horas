using System.Text.RegularExpressions;
using HorasProyecto.Api.Common;

namespace HorasProyecto.Api.Data;

/// <summary>Reglas del código de proyecto: alfanumérico (A-Z, 0-9), máximo 10 caracteres, en mayúsculas.</summary>
public static partial class ProyectoCodigo
{
    public const int MaxLength = 10;

    [GeneratedRegex("^[A-Z0-9]{1,10}$")]
    private static partial Regex Formato();

    /// <summary>
    /// Normaliza (recorta y pasa a mayúsculas) y valida. En generales es obligatorio;
    /// en personales puede quedar vacío (devuelve null).
    /// </summary>
    public static string? Normalizar(string? codigo, TipoProyecto tipo)
    {
        var valor = codigo?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(valor))
        {
            if (tipo == TipoProyecto.General)
            {
                throw ApiException.BadRequest("El código es obligatorio en los proyectos generales.");
            }
            return null;
        }

        if (!Formato().IsMatch(valor))
        {
            throw ApiException.BadRequest(
                $"El código debe ser alfanumérico (solo letras A-Z y números, sin espacios ni símbolos) y tener como máximo {MaxLength} caracteres.");
        }

        return valor;
    }
}
