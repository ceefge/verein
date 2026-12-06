using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Stundenzettel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "zettel_zeile",
                schema: "arbeitsdienst",
                table: "einsaetze",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "stundenzettel",
                schema: "arbeitsdienst",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    termin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erfasst_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stundenzettel", x => x.id);
                    table.ForeignKey(
                        name: "fk_stundenzettel_konten_erfasst_von",
                        column: x => x.erfasst_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stundenzettel_termine_termin_id",
                        column: x => x.termin_id,
                        principalSchema: "events",
                        principalTable: "termine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einsaetze_stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze",
                column: "stundenzettel_id");

            migrationBuilder.CreateIndex(
                name: "ix_stundenzettel_datum",
                schema: "arbeitsdienst",
                table: "stundenzettel",
                column: "datum");

            migrationBuilder.CreateIndex(
                name: "ix_stundenzettel_erfasst_von",
                schema: "arbeitsdienst",
                table: "stundenzettel",
                column: "erfasst_von");

            migrationBuilder.CreateIndex(
                name: "ix_stundenzettel_termin_id",
                schema: "arbeitsdienst",
                table: "stundenzettel",
                column: "termin_id");

            migrationBuilder.AddForeignKey(
                name: "fk_einsaetze_stundenzettel_stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze",
                column: "stundenzettel_id",
                principalSchema: "arbeitsdienst",
                principalTable: "stundenzettel",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
            // Berechtigungsgruppe „Geschäftsstelle“ anlegen und das neue Recht an Admin, Vorstand und Geschäftsstelle vergeben (einmalig).
            migrationBuilder.Sql("""
                INSERT INTO platform.rollen (id, name, rechte)
                SELECT gen_random_uuid(), 'Geschäftsstelle', ARRAY['mitglieder.lesen', 'arbeitsstunden.stundenzettel']
                WHERE NOT EXISTS (SELECT 1 FROM platform.rollen WHERE name = 'Geschäftsstelle');
                UPDATE platform.rollen SET rechte = array_append(rechte, 'arbeitsstunden.stundenzettel')
                WHERE name IN ('Admin', 'Vorstand', 'Geschäftsstelle') AND NOT ('arbeitsstunden.stundenzettel' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'arbeitsstunden.stundenzettel');");

            migrationBuilder.DropForeignKey(
                name: "fk_einsaetze_stundenzettel_stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze");

            migrationBuilder.DropTable(
                name: "stundenzettel",
                schema: "arbeitsdienst");

            migrationBuilder.DropIndex(
                name: "ix_einsaetze_stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze");

            migrationBuilder.DropColumn(
                name: "stundenzettel_id",
                schema: "arbeitsdienst",
                table: "einsaetze");

            migrationBuilder.DropColumn(
                name: "zettel_zeile",
                schema: "arbeitsdienst",
                table: "einsaetze");
        }
    }
}
