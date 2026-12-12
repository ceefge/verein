using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class NutzungSpeicher : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "speicher_standard_mb",
                schema: "platform",
                table: "protokoll_einstellungen",
                type: "integer",
                nullable: false,
                defaultValue: 200);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "nutzungsbedingungen_am",
                schema: "platform",
                table: "konten",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "speicher_max_mb",
                schema: "platform",
                table: "konten",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "speicher_standard_mb",
                schema: "platform",
                table: "protokoll_einstellungen");

            migrationBuilder.DropColumn(
                name: "nutzungsbedingungen_am",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "speicher_max_mb",
                schema: "platform",
                table: "konten");
        }
    }
}
