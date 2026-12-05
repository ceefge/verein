using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Erweiterung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "hafen");

            migrationBuilder.EnsureSchema(
                name: "arbeitsdienst");

            migrationBuilder.EnsureSchema(
                name: "finanzen");

            migrationBuilder.AddColumn<Guid>(
                name: "beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "beitragsgruppen",
                schema: "mitglieder",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    jahresbeitrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    sollstunden = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    stundensatz = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_beitragsgruppen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "bereiche",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    anlage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sortierung = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bereiche", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "boote",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    eigner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    laenge = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    breite = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    tiefgang = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    kiel = table.Column<bool>(type: "boolean", nullable: false),
                    gewicht_kg = table.Column<int>(type: "integer", nullable: true),
                    kennzeichen = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boote", x => x.id);
                    table.ForeignKey(
                        name: "fk_boote_mitglieder_eigner_id",
                        column: x => x.eigner_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "einsaetze",
                schema: "arbeitsdienst",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    stunden = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    taetigkeit = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    termin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    begruendung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einsaetze", x => x.id);
                    table.ForeignKey(
                        name: "fk_einsaetze_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_einsaetze_termine_termin_id",
                        column: x => x.termin_id,
                        principalSchema: "events",
                        principalTable: "termine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ereignisse",
                schema: "mitglieder",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ereignisse", x => x.id);
                    table.ForeignKey(
                        name: "fk_ereignisse_konten_erstellt_von",
                        column: x => x.erstellt_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_ereignisse_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sollbuchungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    jahr = table.Column<int>(type: "integer", nullable: false),
                    herkunft = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    herkunft_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zweck = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    betrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    faellig = table.Column<DateOnly>(type: "date", nullable: false),
                    storniert = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sollbuchungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_sollbuchungen_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warteliste",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anlage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    eingang = table.Column<DateOnly>(type: "date", nullable: false),
                    wunsch_laenge = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    wunsch_breite = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    wunsch_tiefgang = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warteliste", x => x.id);
                    table.ForeignKey(
                        name: "fk_warteliste_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plaetze",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bereich_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sortierung = table.Column<int>(type: "integer", nullable: false),
                    platzart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    max_laenge = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    max_breite = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    wassertiefe = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    faellt_trocken = table.Column<bool>(type: "boolean", nullable: false),
                    strom = table.Column<bool>(type: "boolean", nullable: false),
                    wasser = table.Column<bool>(type: "boolean", nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plaetze", x => x.id);
                    table.ForeignKey(
                        name: "fk_plaetze_bereiche_bereich_id",
                        column: x => x.bereich_id,
                        principalSchema: "hafen",
                        principalTable: "bereiche",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "zahlungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sollbuchung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    betrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    quelle = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zahlungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_zahlungen_konten_erfasst_von",
                        column: x => x.erfasst_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_zahlungen_sollbuchungen_sollbuchung_id",
                        column: x => x.sollbuchung_id,
                        principalSchema: "finanzen",
                        principalTable: "sollbuchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "belegungen",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    platz_id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: true),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    uebergangen = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_belegungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_belegungen_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_belegungen_plaetze_platz_id",
                        column: x => x.platz_id,
                        principalSchema: "hafen",
                        principalTable: "plaetze",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mitglieder_beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder",
                column: "beitragsgruppe_id");

            migrationBuilder.CreateIndex(
                name: "ix_beitragsgruppen_name",
                schema: "mitglieder",
                table: "beitragsgruppen",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_belegungen_boot_id",
                schema: "hafen",
                table: "belegungen",
                column: "boot_id");

            migrationBuilder.CreateIndex(
                name: "ix_belegungen_platz_id_von",
                schema: "hafen",
                table: "belegungen",
                columns: new[] { "platz_id", "von" });

            migrationBuilder.CreateIndex(
                name: "ix_boote_eigner_id",
                schema: "hafen",
                table: "boote",
                column: "eigner_id");

            migrationBuilder.CreateIndex(
                name: "ix_einsaetze_mitglied_id_datum",
                schema: "arbeitsdienst",
                table: "einsaetze",
                columns: new[] { "mitglied_id", "datum" });

            migrationBuilder.CreateIndex(
                name: "ix_einsaetze_status",
                schema: "arbeitsdienst",
                table: "einsaetze",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_einsaetze_termin_id",
                schema: "arbeitsdienst",
                table: "einsaetze",
                column: "termin_id");

            migrationBuilder.CreateIndex(
                name: "ix_ereignisse_erstellt_von",
                schema: "mitglieder",
                table: "ereignisse",
                column: "erstellt_von");

            migrationBuilder.CreateIndex(
                name: "ix_ereignisse_mitglied_id_datum",
                schema: "mitglieder",
                table: "ereignisse",
                columns: new[] { "mitglied_id", "datum" });

            migrationBuilder.CreateIndex(
                name: "ix_plaetze_bereich_id_nummer",
                schema: "hafen",
                table: "plaetze",
                columns: new[] { "bereich_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sollbuchungen_herkunft_herkunft_id_jahr",
                schema: "finanzen",
                table: "sollbuchungen",
                columns: new[] { "herkunft", "herkunft_id", "jahr" });

            migrationBuilder.CreateIndex(
                name: "ix_sollbuchungen_mitglied_id_jahr",
                schema: "finanzen",
                table: "sollbuchungen",
                columns: new[] { "mitglied_id", "jahr" });

            migrationBuilder.CreateIndex(
                name: "ix_warteliste_anlage_status_eingang",
                schema: "hafen",
                table: "warteliste",
                columns: new[] { "anlage", "status", "eingang" });

            migrationBuilder.CreateIndex(
                name: "ix_warteliste_mitglied_id",
                schema: "hafen",
                table: "warteliste",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_zahlungen_erfasst_von",
                schema: "finanzen",
                table: "zahlungen",
                column: "erfasst_von");

            migrationBuilder.CreateIndex(
                name: "ix_zahlungen_sollbuchung_id",
                schema: "finanzen",
                table: "zahlungen",
                column: "sollbuchung_id");

            migrationBuilder.AddForeignKey(
                name: "fk_mitglieder_beitragsgruppen_beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder",
                column: "beitragsgruppe_id",
                principalSchema: "mitglieder",
                principalTable: "beitragsgruppen",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_mitglieder_beitragsgruppen_beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder");

            migrationBuilder.DropTable(
                name: "beitragsgruppen",
                schema: "mitglieder");

            migrationBuilder.DropTable(
                name: "belegungen",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "einsaetze",
                schema: "arbeitsdienst");

            migrationBuilder.DropTable(
                name: "ereignisse",
                schema: "mitglieder");

            migrationBuilder.DropTable(
                name: "warteliste",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "zahlungen",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "boote",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "plaetze",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "sollbuchungen",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "bereiche",
                schema: "hafen");

            migrationBuilder.DropIndex(
                name: "ix_mitglieder_beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder");

            migrationBuilder.DropColumn(
                name: "beitragsgruppe_id",
                schema: "mitglieder",
                table: "mitglieder");
        }
    }
}
