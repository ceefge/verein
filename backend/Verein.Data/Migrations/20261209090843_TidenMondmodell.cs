using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class TidenMondmodell : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ereignisarchiv",
                schema: "tiden",
                table: "pegel",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mondmodell",
                schema: "tiden",
                table: "pegel",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ereignisarchiv",
                schema: "tiden",
                table: "pegel");

            migrationBuilder.DropColumn(
                name: "mondmodell",
                schema: "tiden",
                table: "pegel");
        }
    }
}
