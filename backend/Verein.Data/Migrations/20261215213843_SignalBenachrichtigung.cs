using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class SignalBenachrichtigung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kanal",
                schema: "platform",
                table: "mail_ausgang",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Mail");

            migrationBuilder.AddColumn<string>(
                name: "chat_weg",
                schema: "platform",
                table: "konten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Mail");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "signal_bestaetigt_am",
                schema: "platform",
                table: "konten",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "signal_code_ablauf",
                schema: "platform",
                table: "konten",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signal_code_hash",
                schema: "platform",
                table: "konten",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "signal_code_versuche",
                schema: "platform",
                table: "konten",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "signal_nummer",
                schema: "platform",
                table: "konten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kanal",
                schema: "platform",
                table: "mail_ausgang");

            migrationBuilder.DropColumn(
                name: "chat_weg",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "signal_bestaetigt_am",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "signal_code_ablauf",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "signal_code_hash",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "signal_code_versuche",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "signal_nummer",
                schema: "platform",
                table: "konten");
        }
    }
}
