using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class TipoPresupuestoProyecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "tipo_presupuesto",
                table: "proyectos",
                type: "TEXT",
                maxLength: 1,
                nullable: true);

            // Los proyectos generales existentes pasan a tipo C (presupuesto cerrado), el valor por defecto.
            migrationBuilder.Sql("UPDATE \"proyectos\" SET \"tipo_presupuesto\" = 'C' WHERE \"tipo\" = 'General';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "tipo_presupuesto",
                table: "proyectos");
        }
    }
}
