using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Kassenbuch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "kassenbuch");

            migrationBuilder.CreateTable(
                name: "buchungen",
                schema: "kassenbuch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    jahr = table.Column<int>(type: "integer", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    betrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    kategorie = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    beleg_nr = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    storno_von_id = table.Column<Guid>(type: "uuid", nullable: true),
                    storniert_durch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erfasst_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_buchungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_buchungen_buchungen_storniert_durch_id",
                        column: x => x.storniert_durch_id,
                        principalSchema: "kassenbuch",
                        principalTable: "buchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_buchungen_buchungen_storno_von_id",
                        column: x => x.storno_von_id,
                        principalSchema: "kassenbuch",
                        principalTable: "buchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_buchungen_konten_erfasst_von",
                        column: x => x.erfasst_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "zaehlungen",
                schema: "kassenbuch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    gezaehlt = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    buchbestand = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erfasst_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zaehlungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_zaehlungen_konten_erfasst_von",
                        column: x => x.erfasst_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_datum",
                schema: "kassenbuch",
                table: "buchungen",
                column: "datum");

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_erfasst_von",
                schema: "kassenbuch",
                table: "buchungen",
                column: "erfasst_von");

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_jahr_nummer",
                schema: "kassenbuch",
                table: "buchungen",
                columns: new[] { "jahr", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_storniert_durch_id",
                schema: "kassenbuch",
                table: "buchungen",
                column: "storniert_durch_id");

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_storno_von_id",
                schema: "kassenbuch",
                table: "buchungen",
                column: "storno_von_id");

            migrationBuilder.CreateIndex(
                name: "ix_zaehlungen_datum",
                schema: "kassenbuch",
                table: "zaehlungen",
                column: "datum");

            migrationBuilder.CreateIndex(
                name: "ix_zaehlungen_erfasst_von",
                schema: "kassenbuch",
                table: "zaehlungen",
                column: "erfasst_von");

            // Berechtigungsgruppe „Kassenwart“ anlegen (falls es sie nicht gibt) und beide Kassenbuch-Rechte an Geschäftsstelle und
            // Kassenwart vergeben (einmalig). Admin bekommt alle Rechte beim Start. Das Modul selbst bleibt aus, bis es unter
            // Verwaltung → Module eingeschaltet wird.
            migrationBuilder.Sql("""
                INSERT INTO platform.rollen (id, name, rechte)
                SELECT gen_random_uuid(), 'Kassenwart', ARRAY['kassenbuch.lesen', 'kassenbuch.bearbeiten']
                WHERE NOT EXISTS (SELECT 1 FROM platform.rollen WHERE name = 'Kassenwart');
                UPDATE platform.rollen SET rechte = array_append(rechte, 'kassenbuch.lesen')
                WHERE name IN ('Admin', 'Geschäftsstelle', 'Kassenwart') AND NOT ('kassenbuch.lesen' = ANY(rechte));
                UPDATE platform.rollen SET rechte = array_append(rechte, 'kassenbuch.bearbeiten')
                WHERE name IN ('Admin', 'Geschäftsstelle', 'Kassenwart') AND NOT ('kassenbuch.bearbeiten' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(array_remove(rechte, 'kassenbuch.lesen'), 'kassenbuch.bearbeiten');");

            migrationBuilder.DropTable(
                name: "buchungen",
                schema: "kassenbuch");

            migrationBuilder.DropTable(
                name: "zaehlungen",
                schema: "kassenbuch");
        }
    }
}
