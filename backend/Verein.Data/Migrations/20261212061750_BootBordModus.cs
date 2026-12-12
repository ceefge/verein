using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootBordModus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "bord",
                schema: "hafen",
                table: "boote",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Alle");

            // Bisheriger Haken „nur durch Verwalter“ übernehmen.
            migrationBuilder.Sql("UPDATE hafen.boote SET bord = 'NurVerwalter' WHERE bord_nur_verwalter;");

            migrationBuilder.DropColumn(
                name: "bord_nur_verwalter",
                schema: "hafen",
                table: "boote");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "bord_nur_verwalter",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE hafen.boote SET bord_nur_verwalter = TRUE WHERE bord = 'NurVerwalter';");

            migrationBuilder.DropColumn(
                name: "bord",
                schema: "hafen",
                table: "boote");
        }
    }
}
