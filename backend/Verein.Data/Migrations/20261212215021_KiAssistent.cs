using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class KiAssistent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ki_einstellungen",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    anbieter = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    modell = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    schluessel_geschuetzt = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    tages_limit = table.Column<int>(type: "integer", nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ki_einstellungen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ki_nutzung",
                schema: "platform",
                columns: table => new
                {
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag = table.Column<DateOnly>(type: "date", nullable: false),
                    anfragen = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ki_nutzung", x => new { x.konto_id, x.tag });
                    table.ForeignKey(
                        name: "fk_ki_nutzung_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // KI-Zugang einrichten: Admin und wer Module schaltet. Assistent benutzen: Admin und Vorstand (wie die Demodaten);
            // die Benutzerverwaltung zeigt das Recht je Gruppe (Rechte von Gruppen ändern geht im PoC noch nicht in der Oberfläche).
            // Ohne eingerichteten Zugang passiert nichts.
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'system.ki')
                WHERE (name = 'Admin' OR 'system.module' = ANY(rechte)) AND NOT ('system.ki' = ANY(rechte));
                UPDATE platform.rollen SET rechte = array_append(rechte, 'ki.nutzen')
                WHERE name IN ('Admin', 'Vorstand') AND NOT ('ki.nutzen' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(array_remove(rechte, 'system.ki'), 'ki.nutzen');");
            migrationBuilder.DropTable(
                name: "ki_einstellungen",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "ki_nutzung",
                schema: "platform");
        }
    }
}
