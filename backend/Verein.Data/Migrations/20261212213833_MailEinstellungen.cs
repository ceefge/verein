using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class MailEinstellungen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mail_einstellungen",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    port = table.Column<int>(type: "integer", nullable: false),
                    start_tls = table.Column<bool>(type: "boolean", nullable: false),
                    benutzer = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    kennwort_geschuetzt = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    von = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    von_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    je_minute = table.Column<int>(type: "integer", nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_einstellungen", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mail_einstellungen",
                schema: "platform");
        }
    }
}
