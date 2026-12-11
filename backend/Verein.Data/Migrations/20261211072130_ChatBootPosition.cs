using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatBootPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "boot_id",
                schema: "chat",
                table: "nachrichten",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "boot_name",
                schema: "chat",
                table: "nachrichten",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "breite",
                schema: "chat",
                table: "nachrichten",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "laenge",
                schema: "chat",
                table: "nachrichten",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "boot_id",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "boot_name",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "breite",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "laenge",
                schema: "chat",
                table: "nachrichten");
        }
    }
}
