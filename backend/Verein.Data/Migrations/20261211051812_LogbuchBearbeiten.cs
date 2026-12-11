using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class LogbuchBearbeiten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "bearbeitet",
                schema: "hafen",
                table: "boot_historie",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "eingetragen",
                schema: "hafen",
                table: "boot_historie",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bearbeitet",
                schema: "hafen",
                table: "boot_historie");

            migrationBuilder.DropColumn(
                name: "eingetragen",
                schema: "hafen",
                table: "boot_historie");
        }
    }
}
