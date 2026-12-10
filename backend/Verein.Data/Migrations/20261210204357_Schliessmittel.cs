using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Schliessmittel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "schliessmittel",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schliessmittel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgaben",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    schliessmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ausgaben", x => x.id);
                    table.ForeignKey(
                        name: "fk_ausgaben_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ausgaben_schliessmittel_schliessmittel_id",
                        column: x => x.schliessmittel_id,
                        principalSchema: "schluessel",
                        principalTable: "schliessmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "schliessmittel_tore",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    schliessmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schliessmittel_tore", x => x.id);
                    table.ForeignKey(
                        name: "fk_schliessmittel_tore_schliessmittel_schliessmittel_id",
                        column: x => x.schliessmittel_id,
                        principalSchema: "schluessel",
                        principalTable: "schliessmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_schliessmittel_tore_tore_tor_id",
                        column: x => x.tor_id,
                        principalSchema: "schluessel",
                        principalTable: "tore",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ausgaben_mitglied_id",
                schema: "schluessel",
                table: "ausgaben",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_ausgaben_schliessmittel_id_von",
                schema: "schluessel",
                table: "ausgaben",
                columns: new[] { "schliessmittel_id", "von" });

            migrationBuilder.CreateIndex(
                name: "ix_schliessmittel_nummer",
                schema: "schluessel",
                table: "schliessmittel",
                column: "nummer",
                unique: true,
                filter: "nummer <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_schliessmittel_tore_schliessmittel_id_tor_id",
                schema: "schluessel",
                table: "schliessmittel_tore",
                columns: new[] { "schliessmittel_id", "tor_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schliessmittel_tore_tor_id",
                schema: "schluessel",
                table: "schliessmittel_tore",
                column: "tor_id");

            // Bisherige Freischaltungen (Mitglied × Tor) übernehmen: dieselbe Nummer beim selben Mitglied wird ein Schlüssel für alle
            // seine Tore; ohne Nummer je Freischaltung ein Stück. Tore, die laut Beschreibung per Chip öffnen, ergeben Chips.
            migrationBuilder.Sql("""
                CREATE TEMP TABLE alt_freischaltung AS
                SELECT f.*, t.beschreibung AS tor_beschreibung,
                       CASE WHEN f.schluessel = '' THEN f.id::text ELSE f.schluessel || '|' || f.mitglied_id::text END AS gruppe
                FROM schluessel.freischaltungen f JOIN schluessel.tore t ON t.id = f.tor_id;

                CREATE TEMP TABLE neu_schliessmittel AS
                SELECT gruppe, (array_agg(id ORDER BY von))[1] AS id, min(schluessel) AS nummer, mitglied_id, min(von) AS von,
                       CASE WHEN bool_or(bis IS NULL) THEN NULL ELSE max(bis) END AS bis,
                       coalesce(string_agg(DISTINCT NULLIF(bemerkung, ''), '; '), '') AS bemerkung,
                       bool_or(tor_beschreibung ILIKE '%chip%') AS chip
                FROM alt_freischaltung GROUP BY gruppe, mitglied_id;

                INSERT INTO schluessel.schliessmittel (id, nummer, art, bezeichnung, bemerkung, status)
                SELECT id,
                       CASE WHEN nummer = '' OR rn = 1 THEN nummer ELSE left(nummer, 44) || ' (' || rn || ')' END,
                       CASE WHEN chip THEN 'Chip' ELSE 'Schluessel' END, '', '', 'Aktiv'
                FROM (SELECT n.*, row_number() OVER (PARTITION BY nummer ORDER BY von, id) AS rn FROM neu_schliessmittel n) x;

                INSERT INTO schluessel.schliessmittel_tore (id, schliessmittel_id, tor_id)
                SELECT DISTINCT ON (n.id, a.tor_id) gen_random_uuid(), n.id, a.tor_id
                FROM alt_freischaltung a JOIN neu_schliessmittel n ON n.gruppe = a.gruppe AND n.mitglied_id = a.mitglied_id;

                INSERT INTO schluessel.ausgaben (id, schliessmittel_id, mitglied_id, von, bis, bemerkung)
                SELECT gen_random_uuid(), id, mitglied_id, von, bis, bemerkung FROM neu_schliessmittel;

                DROP TABLE alt_freischaltung;
                DROP TABLE neu_schliessmittel;
                """);

            migrationBuilder.DropTable(
                name: "freischaltungen",
                schema: "schluessel");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ausgaben",
                schema: "schluessel");

            migrationBuilder.DropTable(
                name: "schliessmittel_tore",
                schema: "schluessel");

            migrationBuilder.DropTable(
                name: "schliessmittel",
                schema: "schluessel");

            migrationBuilder.CreateTable(
                name: "freischaltungen",
                schema: "schluessel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: true),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schluessel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    tor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false)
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
        }
    }
}
