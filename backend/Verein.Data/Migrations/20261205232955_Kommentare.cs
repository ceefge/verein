using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Kommentare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kommentare",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    thema = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    eltern_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bearbeitet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kommentare", x => x.id);
                    table.ForeignKey(
                        name: "fk_kommentare_kommentare_eltern_id",
                        column: x => x.eltern_id,
                        principalSchema: "platform",
                        principalTable: "kommentare",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_kommentare_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kommentare_eltern_id",
                schema: "platform",
                table: "kommentare",
                column: "eltern_id");

            migrationBuilder.CreateIndex(
                name: "ix_kommentare_konto_id",
                schema: "platform",
                table: "kommentare",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_kommentare_thema_erstellt_am",
                schema: "platform",
                table: "kommentare",
                columns: new[] { "thema", "erstellt_am" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kommentare",
                schema: "platform");
        }
    }
}
