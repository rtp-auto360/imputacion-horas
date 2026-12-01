using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClienteFaseProyecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cliente",
                table: "proyectos",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fase",
                table: "proyectos",
                type: "TEXT",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cliente",
                table: "proyectos");

            migrationBuilder.DropColumn(
                name: "fase",
                table: "proyectos");
        }
    }
}
