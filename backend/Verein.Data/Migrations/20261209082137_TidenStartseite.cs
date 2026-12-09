using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class TidenStartseite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Bestehende Konten: Anzeige auf der Startseite an, Hafen Bremen (Weserwehr), mit Warnungen.
            migrationBuilder.AddColumn<string>(
                name: "tiden_hafen",
                schema: "platform",
                table: "konten",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "bremen_weserwehr");

            migrationBuilder.AddColumn<bool>(
                name: "tiden_start",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "tiden_warnungen",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "tiden_hafen",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "tiden_start",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "tiden_warnungen",
                schema: "platform",
                table: "konten");
        }
    }
}
