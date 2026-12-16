using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class SignalEinstellungen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "signal_einstellungen",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    absender = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    je_minute = table.Column<int>(type: "integer", nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signal_einstellungen", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "signal_einstellungen",
                schema: "platform");
        }
    }
}
