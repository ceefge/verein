using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class SepaEinzugRuecklastschrift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ablehnungsgrund",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "erster_einzug",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "geprueft_am",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "geprueft_von",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "online_erteilt_am",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "online_ip",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "online_text",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "character varying(3000)",
                maxLength: 3000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quelle",
                schema: "finanzen",
                table: "lastschriftmandate",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Papier");

            migrationBuilder.CreateTable(
                name: "bank_einstellungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    kontoinhaber = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    bank = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    glaeubiger_id = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    vorlauf_tage = table.Column<int>(type: "integer", nullable: false),
                    ruecklastschrift_gebuehr = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bank_einstellungen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lastschrifteinzuege",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    msg_id = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    bis = table.Column<DateOnly>(type: "date", nullable: false),
                    einzugsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    uebergeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    uebergeben_von = table.Column<Guid>(type: "uuid", nullable: true),
                    gebucht_am = table.Column<DateOnly>(type: "date", nullable: true),
                    gebucht_von = table.Column<Guid>(type: "uuid", nullable: true),
                    storniert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    storniert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    storno_grund = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    anzahl = table.Column<int>(type: "integer", nullable: false),
                    summe = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    glaeubiger_name = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    glaeubiger_iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    glaeubiger_bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    glaeubiger_id = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lastschrifteinzuege", x => x.id);
                    table.ForeignKey(
                        name: "fk_lastschrifteinzuege_konten_erstellt_von",
                        column: x => x.erstellt_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "einzug_posten",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    einzug_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rechnung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandatsreferenz = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    mandat_unterschrieben = table.Column<DateOnly>(type: "date", nullable: false),
                    kontoinhaber = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    betrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    sequenz = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    einzugsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    end_to_end_id = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    verwendungszweck = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gebucht_am = table.Column<DateOnly>(type: "date", nullable: true),
                    rueckgabe_am = table.Column<DateOnly>(type: "date", nullable: true),
                    rueckgabe_grund = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    rueckgabe_gebuehr = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    gebuehr_soll_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einzug_posten", x => x.id);
                    table.ForeignKey(
                        name: "fk_einzug_posten_lastschrifteinzuege_einzug_id",
                        column: x => x.einzug_id,
                        principalSchema: "finanzen",
                        principalTable: "lastschrifteinzuege",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_einzug_posten_lastschriftmandate_mandat_id",
                        column: x => x.mandat_id,
                        principalSchema: "finanzen",
                        principalTable: "lastschriftmandate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_einzug_posten_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_einzug_posten_rechnungen_rechnung_id",
                        column: x => x.rechnung_id,
                        principalSchema: "finanzen",
                        principalTable: "rechnungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_einzug_posten_sollbuchungen_gebuehr_soll_id",
                        column: x => x.gebuehr_soll_id,
                        principalSchema: "finanzen",
                        principalTable: "sollbuchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zahlungen_einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen",
                column: "einzug_posten_id");

            migrationBuilder.CreateIndex(
                name: "ix_lastschriftmandate_status",
                schema: "finanzen",
                table: "lastschriftmandate",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_einzug_id",
                schema: "finanzen",
                table: "einzug_posten",
                column: "einzug_id");

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_end_to_end_id",
                schema: "finanzen",
                table: "einzug_posten",
                column: "end_to_end_id");

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_gebuehr_soll_id",
                schema: "finanzen",
                table: "einzug_posten",
                column: "gebuehr_soll_id");

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_mandat_id",
                schema: "finanzen",
                table: "einzug_posten",
                column: "mandat_id");

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_mitglied_id_rueckgabe_am",
                schema: "finanzen",
                table: "einzug_posten",
                columns: new[] { "mitglied_id", "rueckgabe_am" });

            migrationBuilder.CreateIndex(
                name: "ix_einzug_posten_rechnung_id",
                schema: "finanzen",
                table: "einzug_posten",
                column: "rechnung_id");

            migrationBuilder.CreateIndex(
                name: "ix_lastschrifteinzuege_erstellt_von",
                schema: "finanzen",
                table: "lastschrifteinzuege",
                column: "erstellt_von");

            migrationBuilder.CreateIndex(
                name: "ix_lastschrifteinzuege_msg_id",
                schema: "finanzen",
                table: "lastschrifteinzuege",
                column: "msg_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lastschrifteinzuege_status",
                schema: "finanzen",
                table: "lastschrifteinzuege",
                column: "status");

            migrationBuilder.AddForeignKey(
                name: "fk_zahlungen_einzug_posten_einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen",
                column: "einzug_posten_id",
                principalSchema: "finanzen",
                principalTable: "einzug_posten",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_zahlungen_einzug_posten_einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen");

            migrationBuilder.DropTable(
                name: "bank_einstellungen",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "einzug_posten",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "lastschrifteinzuege",
                schema: "finanzen");

            migrationBuilder.DropIndex(
                name: "ix_zahlungen_einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen");

            migrationBuilder.DropIndex(
                name: "ix_lastschriftmandate_status",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "einzug_posten_id",
                schema: "finanzen",
                table: "zahlungen");

            migrationBuilder.DropColumn(
                name: "ablehnungsgrund",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "erster_einzug",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "geprueft_am",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "geprueft_von",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "online_erteilt_am",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "online_ip",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "online_text",
                schema: "finanzen",
                table: "lastschriftmandate");

            migrationBuilder.DropColumn(
                name: "quelle",
                schema: "finanzen",
                table: "lastschriftmandate");
        }
    }
}
