using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatAnhaenge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "nachricht_anhaenge",
                schema: "chat",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nachricht_id = table.Column<Guid>(type: "uuid", nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    groesse = table.Column<int>(type: "integer", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nachricht_anhaenge", x => x.id);
                    table.ForeignKey(
                        name: "fk_nachricht_anhaenge_nachrichten_nachricht_id",
                        column: x => x.nachricht_id,
                        principalSchema: "chat",
                        principalTable: "nachrichten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_nachricht_anhaenge_nachricht_id_nr",
                schema: "chat",
                table: "nachricht_anhaenge",
                columns: new[] { "nachricht_id", "nr" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nachricht_anhaenge",
                schema: "chat");
        }
    }
}
