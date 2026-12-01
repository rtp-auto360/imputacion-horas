using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HorasProyecto.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auditoria",
                columns: table => new
                {
                    id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    fecha = table.Column<DateTime>(type: "TEXT", nullable: false),
                    entidad = table.Column<string>(type: "TEXT", nullable: false),
                    entidad_id = table.Column<string>(type: "TEXT", nullable: true),
                    accion = table.Column<string>(type: "TEXT", nullable: false),
                    usuario = table.Column<string>(type: "TEXT", nullable: false),
                    impersonando = table.Column<string>(type: "TEXT", nullable: true),
                    antes = table.Column<string>(type: "TEXT", nullable: true),
                    despues = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditoria", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "configuracion",
                columns: table => new
                {
                    clave = table.Column<string>(type: "TEXT", nullable: false),
                    valor = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configuracion", x => x.clave);
                });

            migrationBuilder.CreateTable(
                name: "proyectos",
                columns: table => new
                {
                    id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    codigo = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    nombre = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    descripcion = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    tipo = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    propietario_email = table.Column<string>(type: "TEXT", nullable: true),
                    propietario_nombre = table.Column<string>(type: "TEXT", nullable: true),
                    fecha_desde = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    fecha_hasta = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    creado_por = table.Column<string>(type: "TEXT", nullable: false),
                    creado_en = table.Column<DateTime>(type: "TEXT", nullable: false),
                    modificado_por = table.Column<string>(type: "TEXT", nullable: true),
                    modificado_en = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proyectos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "imputaciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    proyecto_id = table.Column<int>(type: "INTEGER", nullable: false),
                    usuario_email = table.Column<string>(type: "TEXT", nullable: false),
                    usuario_nombre = table.Column<string>(type: "TEXT", nullable: true),
                    fecha = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    horas_imputadas = table.Column<double>(type: "REAL", nullable: false),
                    horas_rectificadas = table.Column<double>(type: "REAL", nullable: false),
                    creado_por = table.Column<string>(type: "TEXT", nullable: false),
                    creado_en = table.Column<DateTime>(type: "TEXT", nullable: false),
                    modificado_por = table.Column<string>(type: "TEXT", nullable: true),
                    modificado_en = table.Column<DateTime>(type: "TEXT", nullable: true),
                    rectificado_por = table.Column<string>(type: "TEXT", nullable: true),
                    rectificado_en = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imputaciones", x => x.id);
                    table.ForeignKey(
                        name: "FK_imputaciones_proyectos_proyecto_id",
                        column: x => x.proyecto_id,
                        principalTable: "proyectos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proyecto_usuarios",
                columns: table => new
                {
                    proyecto_id = table.Column<int>(type: "INTEGER", nullable: false),
                    usuario_email = table.Column<string>(type: "TEXT", nullable: false),
                    usuario_nombre = table.Column<string>(type: "TEXT", nullable: true),
                    asignado_por = table.Column<string>(type: "TEXT", nullable: false),
                    asignado_en = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proyecto_usuarios", x => new { x.proyecto_id, x.usuario_email });
                    table.ForeignKey(
                        name: "FK_proyecto_usuarios_proyectos_proyecto_id",
                        column: x => x.proyecto_id,
                        principalTable: "proyectos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_entidad_entidad_id",
                table: "auditoria",
                columns: new[] { "entidad", "entidad_id" });

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_fecha",
                table: "auditoria",
                column: "fecha");

            migrationBuilder.CreateIndex(
                name: "IX_imputaciones_proyecto_id_usuario_email_fecha",
                table: "imputaciones",
                columns: new[] { "proyecto_id", "usuario_email", "fecha" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_imputaciones_usuario_email_fecha",
                table: "imputaciones",
                columns: new[] { "usuario_email", "fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_proyecto_usuarios_usuario_email",
                table: "proyecto_usuarios",
                column: "usuario_email");

            migrationBuilder.CreateIndex(
                name: "IX_proyectos_propietario_email",
                table: "proyectos",
                column: "propietario_email");

            migrationBuilder.CreateIndex(
                name: "IX_proyectos_tipo",
                table: "proyectos",
                column: "tipo");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "auditoria");

            migrationBuilder.DropTable(
                name: "configuracion");

            migrationBuilder.DropTable(
                name: "imputaciones");

            migrationBuilder.DropTable(
                name: "proyecto_usuarios");

            migrationBuilder.DropTable(
                name: "proyectos");
        }
    }
}
