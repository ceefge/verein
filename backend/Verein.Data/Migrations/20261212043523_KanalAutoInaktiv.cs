using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class KanalAutoInaktiv : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "chat_inaktiv_monate",
                schema: "platform",
                table: "protokoll_einstellungen",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "aktiv_seit",
                schema: "chat",
                table: "kanaele",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "inaktiv_hinweis_am",
                schema: "chat",
                table: "kanaele",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "chat_inaktiv_monate",
                schema: "platform",
                table: "protokoll_einstellungen");

            migrationBuilder.DropColumn(
                name: "aktiv_seit",
                schema: "chat",
                table: "kanaele");

            migrationBuilder.DropColumn(
                name: "inaktiv_hinweis_am",
                schema: "chat",
                table: "kanaele");
        }
    }
}
