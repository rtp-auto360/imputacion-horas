using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CodigoProyecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "codigo",
                table: "proyectos",
                type: "TEXT",
                maxLength: 10,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 50);

            migrationBuilder.CreateIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos",
                column: "codigo",
                unique: true,
                filter: "tipo = 'General'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_proyectos_codigo",
                table: "proyectos");

            migrationBuilder.AlterColumn<string>(
                name: "codigo",
                table: "proyectos",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 10,
                oldNullable: true);
        }
    }
}
