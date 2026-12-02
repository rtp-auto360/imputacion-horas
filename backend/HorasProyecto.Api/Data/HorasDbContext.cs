using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HorasProyecto.Api.Data;

public sealed class HorasDbContext(DbContextOptions<HorasDbContext> options) : DbContext(options)
{
    public DbSet<Proyecto> Proyectos => Set<Proyecto>();
    public DbSet<ProyectoUsuario> ProyectoUsuarios => Set<ProyectoUsuario>();
    public DbSet<Imputacion> Imputaciones => Set<Imputacion>();
    public DbSet<Auditoria> Auditoria => Set<Auditoria>();
    public DbSet<ConfiguracionItem> Configuracion => Set<ConfiguracionItem>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Proyecto>(e =>
        {
            e.ToTable("proyectos");
            e.Property(p => p.Codigo).HasMaxLength(ProyectoCodigo.MaxLength);
            // Unicidad de generales por código + fase: índice de expresión creado en la migración CodigoFaseUnicos
            // (EF no modela expresiones). Aquí solo un índice normal para búsquedas por código.
            e.HasIndex(p => p.Codigo);
            e.Property(p => p.Nombre).HasMaxLength(200);
            e.Property(p => p.Cliente).HasMaxLength(200);
            e.Property(p => p.Fase).HasMaxLength(200);
            e.Property(p => p.Descripcion).HasMaxLength(2000);
            e.Property(p => p.TipoPresupuesto).HasMaxLength(1);
            e.Property(p => p.SupervisorEmail).HasMaxLength(320);
            e.Property(p => p.SupervisorNombre).HasMaxLength(200);
            e.Property(p => p.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(p => p.Tipo);
            e.HasIndex(p => p.PropietarioEmail);
        });

        model.Entity<ProyectoUsuario>(e =>
        {
            e.ToTable("proyecto_usuarios");
            e.HasKey(pu => new { pu.ProyectoId, pu.UsuarioEmail });
            e.HasIndex(pu => pu.UsuarioEmail);
            e.HasOne(pu => pu.Proyecto)
                .WithMany(p => p.Asignaciones)
                .HasForeignKey(pu => pu.ProyectoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Imputacion>(e =>
        {
            e.ToTable("imputaciones");
            e.HasIndex(i => new { i.ProyectoId, i.UsuarioEmail, i.Fecha }).IsUnique();
            e.HasIndex(i => new { i.UsuarioEmail, i.Fecha });
            // Borrar un proyecto con horas es una acción explícita del admin: se borran antes las imputaciones.
            e.HasOne(i => i.Proyecto)
                .WithMany(p => p.Imputaciones)
                .HasForeignKey(i => i.ProyectoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Auditoria>(e =>
        {
            e.ToTable("auditoria");
            e.HasIndex(a => a.Fecha);
            e.HasIndex(a => new { a.Entidad, a.EntidadId });
        });

        model.Entity<ConfiguracionItem>(e =>
        {
            e.ToTable("configuracion");
            e.HasKey(c => c.Clave);
        });

        // Columnas en snake_case. Los DateTime se guardan en UTC y SQLite pierde el Kind: se restaura al leer.
        foreach (var entity in model.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
                if (property.ClrType == typeof(DateTime))
                {
                    property.SetValueConverter(UtcConverter);
                }
                else if (property.ClrType == typeof(DateTime?))
                {
                    property.SetValueConverter(NullableUtcConverter);
                }
            }
        }
    }

    private static readonly ValueConverter<DateTime, DateTime> UtcConverter = new(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> NullableUtcConverter = new(
        v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v : v.Value.ToUniversalTime()) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    private static string ToSnakeCase(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                sb.Append('_');
            }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
