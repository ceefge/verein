using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Rechnungen_Arbeitsdienst_Mail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "chat_mail",
                schema: "platform",
                table: "konten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Keine");

            migrationBuilder.AddColumn<Guid>(
                name: "chat_mail_gemeldet_bis",
                schema: "platform",
                table: "konten",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "chat_mail_letzter_tag",
                schema: "platform",
                table: "konten",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "chat_mail_uhrzeit",
                schema: "platform",
                table: "konten",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(18, 0, 0));

            migrationBuilder.CreateTable(
                name: "mail_ausgang",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    an = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    an_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    betreff = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    anlass = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bezug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    versuche = table.Column<int>(type: "integer", nullable: false),
                    fehler = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    naechster_versuch = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    gesendet = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_ausgang", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "nummernkreise",
                schema: "finanzen",
                columns: table => new
                {
                    jahr = table.Column<int>(type: "integer", nullable: false),
                    letzte = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nummernkreise", x => x.jahr);
                });

            migrationBuilder.CreateTable(
                name: "rechnungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    jahr = table.Column<int>(type: "integer", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    datum = table.Column<DateOnly>(type: "date", nullable: true),
                    faellig = table.Column<DateOnly>(type: "date", nullable: true),
                    versandweg = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    versendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    betrag = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    inhalt = table.Column<string>(type: "jsonb", nullable: true),
                    pdf = table.Column<byte[]>(type: "bytea", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rechnungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_rechnungen_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mail_anhaenge",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mail_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    inhalt = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_anhaenge", x => x.id);
                    table.ForeignKey(
                        name: "fk_mail_anhaenge_mail_ausgang_mail_id",
                        column: x => x.mail_id,
                        principalSchema: "platform",
                        principalTable: "mail_ausgang",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sollbuchungen_rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen",
                column: "rechnung_id");

            migrationBuilder.CreateIndex(
                name: "ix_mail_anhaenge_mail_id",
                schema: "platform",
                table: "mail_anhaenge",
                column: "mail_id");

            migrationBuilder.CreateIndex(
                name: "ix_mail_ausgang_bezug_id",
                schema: "platform",
                table: "mail_ausgang",
                column: "bezug_id");

            migrationBuilder.CreateIndex(
                name: "ix_mail_ausgang_status_naechster_versuch",
                schema: "platform",
                table: "mail_ausgang",
                columns: new[] { "status", "naechster_versuch" });

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_jahr_status",
                schema: "finanzen",
                table: "rechnungen",
                columns: new[] { "jahr", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_mitglied_id",
                schema: "finanzen",
                table: "rechnungen",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_nummer",
                schema: "finanzen",
                table: "rechnungen",
                column: "nummer",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_sollbuchungen_rechnungen_rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen",
                column: "rechnung_id",
                principalSchema: "finanzen",
                principalTable: "rechnungen",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_sollbuchungen_rechnungen_rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen");

            migrationBuilder.DropTable(
                name: "mail_anhaenge",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "nummernkreise",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "rechnungen",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "mail_ausgang",
                schema: "platform");

            migrationBuilder.DropIndex(
                name: "ix_sollbuchungen_rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen");

            migrationBuilder.DropColumn(
                name: "rechnung_id",
                schema: "finanzen",
                table: "sollbuchungen");

            migrationBuilder.DropColumn(
                name: "chat_mail",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "chat_mail_gemeldet_bis",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "chat_mail_letzter_tag",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "chat_mail_uhrzeit",
                schema: "platform",
                table: "konten");
        }
    }
}
