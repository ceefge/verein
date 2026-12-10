using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class SchluesselTore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "schluessel");

            migrationBuilder.CreateTable(
                name: "tore",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    beschreibung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tore", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "freischaltungen",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: true),
                    schluessel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_freischaltungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_freischaltungen_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_freischaltungen_tore_tor_id",
                        column: x => x.tor_id,
                        principalSchema: "schluessel",
                        principalTable: "tore",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_freischaltungen_mitglied_id",
                schema: "schluessel",
                table: "freischaltungen",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_freischaltungen_tor_id_von",
                schema: "schluessel",
                table: "freischaltungen",
                columns: new[] { "tor_id", "von" });

            migrationBuilder.CreateIndex(
                name: "ix_tore_name",
                schema: "schluessel",
                table: "tore",
                column: "name",
                unique: true);
            // Schlüssel verwalten dürfen zunächst Admin, Vorstand, Hafenwart und Geschäftsstelle (in der Benutzerverwaltung anpassbar).
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'schluessel.lesen')
                WHERE name IN ('Admin', 'Vorstand', 'Hafenwart', 'Geschäftsstelle') AND NOT ('schluessel.lesen' = ANY(rechte));
                UPDATE platform.rollen SET rechte = array_append(rechte, 'schluessel.bearbeiten')
                WHERE name IN ('Admin', 'Vorstand', 'Hafenwart', 'Geschäftsstelle') AND NOT ('schluessel.bearbeiten' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(array_remove(rechte, 'schluessel.lesen'), 'schluessel.bearbeiten');");

            migrationBuilder.DropTable(
                name: "freischaltungen",
                schema: "schluessel");

            migrationBuilder.DropTable(
                name: "tore",
                schema: "schluessel");
        }
    }
}
