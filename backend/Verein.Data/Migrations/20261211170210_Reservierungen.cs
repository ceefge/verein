using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Reservierungen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reservierungen",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bis = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservierungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_reservierungen_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reservierungen_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reservierungen_boot_id_bis",
                schema: "hafen",
                table: "reservierungen",
                columns: new[] { "boot_id", "bis" });

            migrationBuilder.CreateIndex(
                name: "ix_reservierungen_mitglied_id",
                schema: "hafen",
                table: "reservierungen",
                column: "mitglied_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reservierungen",
                schema: "hafen");
        }
    }
}
