using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class YardstickPolare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "polare",
                schema: "hafen",
                table: "boote",
                type: "character varying(20000)",
                maxLength: 20000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "yardstick",
                schema: "hafen",
                table: "boote",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "yardstick_quelle",
                schema: "hafen",
                table: "boote",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "polare",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "yardstick",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "yardstick_quelle",
                schema: "hafen",
                table: "boote");
        }
    }
}
