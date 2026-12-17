using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class FahrtLogbuch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "mitfahrt_id",
                schema: "hafen",
                table: "boot_historie",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_boot_historie_mitfahrt_id",
                schema: "hafen",
                table: "boot_historie",
                column: "mitfahrt_id");

            migrationBuilder.AddForeignKey(
                name: "fk_boot_historie_mitfahrten_mitfahrt_id",
                schema: "hafen",
                table: "boot_historie",
                column: "mitfahrt_id",
                principalSchema: "hafen",
                principalTable: "mitfahrten",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_boot_historie_mitfahrten_mitfahrt_id",
                schema: "hafen",
                table: "boot_historie");

            migrationBuilder.DropIndex(
                name: "ix_boot_historie_mitfahrt_id",
                schema: "hafen",
                table: "boot_historie");

            migrationBuilder.DropColumn(
                name: "mitfahrt_id",
                schema: "hafen",
                table: "boot_historie");
        }
    }
}
