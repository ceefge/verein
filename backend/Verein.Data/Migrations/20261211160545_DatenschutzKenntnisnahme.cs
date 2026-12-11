using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class DatenschutzKenntnisnahme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "kenntnisnahme_ab",
                schema: "platform",
                table: "rechtstexte",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "datenschutz_gelesen_am",
                schema: "platform",
                table: "konten",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kenntnisnahme_ab",
                schema: "platform",
                table: "rechtstexte");

            migrationBuilder.DropColumn(
                name: "datenschutz_gelesen_am",
                schema: "platform",
                table: "konten");
        }
    }
}
