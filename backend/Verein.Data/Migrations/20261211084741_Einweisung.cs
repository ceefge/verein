using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Einweisung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "einweiser_id",
                schema: "hafen",
                table: "bootsleute",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_bootsleute_einweiser_id",
                schema: "hafen",
                table: "bootsleute",
                column: "einweiser_id");

            migrationBuilder.AddForeignKey(
                name: "fk_bootsleute_mitglieder_einweiser_id",
                schema: "hafen",
                table: "bootsleute",
                column: "einweiser_id",
                principalSchema: "mitglieder",
                principalTable: "mitglieder",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_bootsleute_mitglieder_einweiser_id",
                schema: "hafen",
                table: "bootsleute");

            migrationBuilder.DropIndex(
                name: "ix_bootsleute_einweiser_id",
                schema: "hafen",
                table: "bootsleute");

            migrationBuilder.DropColumn(
                name: "einweiser_id",
                schema: "hafen",
                table: "bootsleute");
        }
    }
}
