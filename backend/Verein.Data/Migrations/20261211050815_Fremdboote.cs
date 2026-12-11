using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Fremdboote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fremd_eigner",
                schema: "hafen",
                table: "boote",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "fremdboot",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "fremd_eigner",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "fremdboot",
                schema: "hafen",
                table: "boote");
        }
    }
}
