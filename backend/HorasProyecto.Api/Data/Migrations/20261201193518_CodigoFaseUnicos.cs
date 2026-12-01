using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CodigoFaseUnicos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos");

            migrationBuilder.CreateIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos",
                column: "codigo");

            // Generales: código + fase únicos (sin fase cuenta como fase vacía).
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX \"UX_proyectos_general_codigo_fase\" ON \"proyectos\" (\"codigo\", ifnull(\"fase\", '')) WHERE \"tipo\" = 'General';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"UX_proyectos_general_codigo_fase\";");

            migrationBuilder.DropIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos");

            migrationBuilder.CreateIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos",
                column: "codigo",
                unique: true,
                filter: "tipo = 'General'");
        }
    }
}
