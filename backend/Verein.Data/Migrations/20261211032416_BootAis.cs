using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootAis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ais",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ais_tracking",
                schema: "hafen",
                table: "boote",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Aus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ais",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "ais_tracking",
                schema: "hafen",
                table: "boote");
        }
    }
}
