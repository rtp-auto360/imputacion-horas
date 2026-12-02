namespace HorasProyecto.Api.Data;

public enum TipoProyecto
{
    General,
    Personal,
}

public sealed class Proyecto
{
    public int Id { get; set; }
    /// <summary>
    /// Obligatorio en generales (código + fase únicos entre generales); opcional en personales.
    /// Alfanumérico, máx. 10, guardado en mayúsculas. Ver ProyectoCodigo.
    /// </summary>
    public string? Codigo { get; set; }
    public string Nombre { get; set; } = "";
    public string? Cliente { get; set; }
    public string? Fase { get; set; }
    public string? Descripcion { get; set; }
    public TipoProyecto Tipo { get; set; }

    /// <summary>Solo proyectos personales: email (minúsculas) del usuario propietario.</summary>
    public string? PropietarioEmail { get; set; }
    public string? PropietarioNombre { get; set; }

    /// <summary>Solo proyectos generales: rango en el que se puede imputar (inclusive).</summary>
    public DateOnly? FechaDesde { get; set; }
    public DateOnly? FechaHasta { get; set; }

    /// <summary>Solo proyectos generales: horas presupuestadas (≥ 0, por defecto 0). En personales siempre 0.</summary>
    public double Presupuesto { get; set; }

    /// <summary>Solo generales: tipo de presupuesto C/A/S/M (ver TiposPresupuesto). Por defecto C. En personales, null.</summary>
    public string? TipoPresupuesto { get; set; }

    /// <summary>Solo generales: supervisor (email en minúsculas de un usuario con acceso a la aplicación). Opcional.</summary>
    public string? SupervisorEmail { get; set; }
    public string? SupervisorNombre { get; set; }

    public string CreadoPor { get; set; } = "";
    public DateTime CreadoEn { get; set; }
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }

    public List<Imputacion> Imputaciones { get; set; } = [];
    public List<ProyectoUsuario> Asignaciones { get; set; } = [];
}

/// <summary>Asignación de un proyecto general a un usuario.</summary>
public sealed class ProyectoUsuario
{
    public int ProyectoId { get; set; }
    public string UsuarioEmail { get; set; } = "";
    public string? UsuarioNombre { get; set; }
    public string AsignadoPor { get; set; } = "";
    public DateTime AsignadoEn { get; set; }

    public Proyecto Proyecto { get; set; } = null!;
}

public sealed class Imputacion
{
    public int Id { get; set; }
    public int ProyectoId { get; set; }
    public string UsuarioEmail { get; set; } = "";
    public string? UsuarioNombre { get; set; }
    public DateOnly Fecha { get; set; }

    /// <summary>Horas que introdujo el consultor.</summary>
    public double HorasImputadas { get; set; }

    /// <summary>Valor vigente (el que cuenta en totales). Igual a HorasImputadas salvo rectificación de un admin.</summary>
    public double HorasRectificadas { get; set; }

    public string CreadoPor { get; set; } = "";
    public DateTime CreadoEn { get; set; }
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }

    /// <summary>Si tiene valor, un admin rectificó la imputación y queda bloqueada para el consultor.</summary>
    public string? RectificadoPor { get; set; }
    public DateTime? RectificadoEn { get; set; }

    public Proyecto Proyecto { get; set; } = null!;
}

public sealed class Auditoria
{
    public long Id { get; set; }
    public DateTime Fecha { get; set; }
    public string Entidad { get; set; } = "";
    public string? EntidadId { get; set; }
    public string Accion { get; set; } = "";

    /// <summary>Usuario real que hace la acción (el admin, si está impersonando).</summary>
    public string Usuario { get; set; } = "";

    /// <summary>Usuario impersonado, si lo hay.</summary>
    public string? Impersonando { get; set; }
    public string? Antes { get; set; }
    public string? Despues { get; set; }
}

public sealed class ConfiguracionItem
{
    public string Clave { get; set; } = "";
    public string Valor { get; set; } = "";
}
