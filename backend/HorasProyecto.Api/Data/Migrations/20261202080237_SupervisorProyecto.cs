using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SupervisorProyecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "supervisor_email",
                table: "proyectos",
                type: "TEXT",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "supervisor_nombre",
                table: "proyectos",
                type: "TEXT",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "supervisor_email",
                table: "proyectos");

            migrationBuilder.DropColumn(
                name: "supervisor_nombre",
                table: "proyectos");
        }
    }
}
