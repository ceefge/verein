using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BordMitfahrt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "bord_nur_verwalter",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "mitfahrten",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gast = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ein = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aus = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ein_breite = table.Column<double>(type: "double precision", nullable: true),
                    ein_laenge = table.Column<double>(type: "double precision", nullable: true),
                    aus_breite = table.Column<double>(type: "double precision", nullable: true),
                    aus_laenge = table.Column<double>(type: "double precision", nullable: true),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mitfahrten", x => x.id);
                    table.ForeignKey(
                        name: "fk_mitfahrten_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_mitfahrten_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mitfahrten_boot_id_aus",
                schema: "hafen",
                table: "mitfahrten",
                columns: new[] { "boot_id", "aus" });

            migrationBuilder.CreateIndex(
                name: "ix_mitfahrten_mitglied_id_aus",
                schema: "hafen",
                table: "mitfahrten",
                columns: new[] { "mitglied_id", "aus" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mitfahrten",
                schema: "hafen");

            migrationBuilder.DropColumn(
                name: "bord_nur_verwalter",
                schema: "hafen",
                table: "boote");
        }
    }
}
