using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class TermineMail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "termine_mail",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "einladungen",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    termin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    gesendet = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    antwort = table.Column<bool>(type: "boolean", nullable: true),
                    beantwortet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einladungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_einladungen_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_einladungen_termine_termin_id",
                        column: x => x.termin_id,
                        principalSchema: "events",
                        principalTable: "termine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einladungen_konto_id",
                schema: "events",
                table: "einladungen",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_einladungen_termin_id_konto_id",
                schema: "events",
                table: "einladungen",
                columns: new[] { "termin_id", "konto_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_einladungen_token_hash",
                schema: "events",
                table: "einladungen",
                column: "token_hash",
                unique: true);

            // Neue Voreinstellung für die tägliche Chat-Zusammenfassung: 16:00 (wer „täglich“ gewählt hat, behält seine Uhrzeit).
            migrationBuilder.Sql("UPDATE platform.konten SET chat_mail_uhrzeit = TIME '16:00' WHERE chat_mail <> 'Taeglich';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "einladungen",
                schema: "events");

            migrationBuilder.DropColumn(
                name: "termine_mail",
                schema: "platform",
                table: "konten");
        }
    }
}
