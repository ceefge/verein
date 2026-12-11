using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class LogbuchFotoDaten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "aufnahme_zeit",
                schema: "hafen",
                table: "boot_historie",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "breite",
                schema: "hafen",
                table: "boot_historie",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "laenge",
                schema: "hafen",
                table: "boot_historie",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "aufnahme_zeit",
                schema: "hafen",
                table: "boot_historie");

            migrationBuilder.DropColumn(
                name: "breite",
                schema: "hafen",
                table: "boot_historie");

            migrationBuilder.DropColumn(
                name: "laenge",
                schema: "hafen",
                table: "boot_historie");
        }
    }
}
