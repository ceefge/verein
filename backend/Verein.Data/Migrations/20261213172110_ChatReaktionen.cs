using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatReaktionen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "nachricht_reaktionen",
                schema: "chat",
                columns: table => new
                {
                    nachricht_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    symbol = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nachricht_reaktionen", x => new { x.nachricht_id, x.konto_id, x.symbol });
                    table.ForeignKey(
                        name: "fk_nachricht_reaktionen_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_nachricht_reaktionen_nachrichten_nachricht_id",
                        column: x => x.nachricht_id,
                        principalSchema: "chat",
                        principalTable: "nachrichten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_nachricht_reaktionen_konto_id",
                schema: "chat",
                table: "nachricht_reaktionen",
                column: "konto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nachricht_reaktionen",
                schema: "chat");
        }
    }
}
