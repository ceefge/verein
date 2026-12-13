using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Lastschriftmandat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "mandat_id",
                schema: "finanzen",
                table: "rechnungen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zahlweg",
                schema: "finanzen",
                table: "rechnungen",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ueberweisung");

            migrationBuilder.AddColumn<string>(
                name: "zahlungsweise",
                schema: "mitglieder",
                table: "mitglieder",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ueberweisung");

            migrationBuilder.CreateTable(
                name: "lastschriftmandate",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandatsreferenz = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    unterschrieben = table.Column<DateOnly>(type: "date", nullable: false),
                    kontoinhaber = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    iban_geschuetzt = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    iban_maskiert = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    erste_nutzung = table.Column<DateOnly>(type: "date", nullable: true),
                    letzte_nutzung = table.Column<DateOnly>(type: "date", nullable: true),
                    widerrufen_am = table.Column<DateOnly>(type: "date", nullable: true),
                    widerruf_notiz = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    scan_daten = table.Column<byte[]>(type: "bytea", nullable: true),
                    scan_mime_typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    scan_dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lastschriftmandate", x => x.id);
                    table.ForeignKey(
                        name: "fk_lastschriftmandate_konten_erstellt_von",
                        column: x => x.erstellt_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_lastschriftmandate_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_mandat_id",
                schema: "finanzen",
                table: "rechnungen",
                column: "mandat_id");

            migrationBuilder.CreateIndex(
                name: "ix_lastschriftmandate_erstellt_von",
                schema: "finanzen",
                table: "lastschriftmandate",
                column: "erstellt_von");

            migrationBuilder.CreateIndex(
                name: "ix_lastschriftmandate_mandatsreferenz",
                schema: "finanzen",
                table: "lastschriftmandate",
                column: "mandatsreferenz",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lastschriftmandate_mitglied_aktiv",
                schema: "finanzen",
                table: "lastschriftmandate",
                column: "mitglied_id",
                unique: true,
                filter: "status = 'Aktiv'");

            migrationBuilder.CreateIndex(
                name: "ix_lastschriftmandate_mitglied_id",
                schema: "finanzen",
                table: "lastschriftmandate",
                column: "mitglied_id");

            migrationBuilder.AddForeignKey(
                name: "fk_rechnungen_lastschriftmandate_mandat_id",
                schema: "finanzen",
                table: "rechnungen",
                column: "mandat_id",
                principalSchema: "finanzen",
                principalTable: "lastschriftmandate",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_rechnungen_lastschriftmandate_mandat_id",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.DropTable(
                name: "lastschriftmandate",
                schema: "finanzen");

            migrationBuilder.DropIndex(
                name: "ix_rechnungen_mandat_id",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.DropColumn(
                name: "mandat_id",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.DropColumn(
                name: "zahlweg",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.DropColumn(
                name: "zahlungsweise",
                schema: "mitglieder",
                table: "mitglieder");
        }
    }
}
