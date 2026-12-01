using System.Text.Json;
using HorasProyecto.Api.Auth;
using HorasProyecto.Api.Data;

namespace HorasProyecto.Api.Auditing;

/// <summary>
/// Registra cambios de negocio. La entrada se añade al mismo DbContext, así que se guarda
/// en la misma transacción que el cambio auditado (al llamar a SaveChanges).
/// </summary>
public sealed class AuditService(HorasDbContext db, CurrentUser user)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Add(string entidad, object? entidadId, string accion, object? antes, object? despues)
    {
        db.Auditoria.Add(new Auditoria
        {
            Fecha = DateTime.UtcNow,
            Entidad = entidad,
            EntidadId = entidadId?.ToString(),
            Accion = accion,
            Usuario = user.RealEmail,
            Impersonando = user.IsImpersonating ? user.Email : null,
            Antes = antes is null ? null : JsonSerializer.Serialize(antes, Json),
            Despues = despues is null ? null : JsonSerializer.Serialize(despues, Json),
        });
    }
}
