using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class TidenTagesverlauf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "breite",
                schema: "tiden",
                table: "pegel",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kurve",
                schema: "tiden",
                table: "pegel",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "laenge",
                schema: "tiden",
                table: "pegel",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "breite",
                schema: "tiden",
                table: "pegel");

            migrationBuilder.DropColumn(
                name: "kurve",
                schema: "tiden",
                table: "pegel");

            migrationBuilder.DropColumn(
                name: "laenge",
                schema: "tiden",
                table: "pegel");
        }
    }
}
