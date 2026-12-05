using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Liegeplatzabrechnung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_rechnungen_jahr_status",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.AddColumn<string>(
                name: "art",
                schema: "finanzen",
                table: "rechnungen",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Beitrag");

            migrationBuilder.CreateTable(
                name: "tarife",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    anlage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bis_laenge = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    pauschale = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    je_meter = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tarife", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_jahr_art_status",
                schema: "finanzen",
                table: "rechnungen",
                columns: new[] { "jahr", "art", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_tarife_anlage_bis_laenge",
                schema: "hafen",
                table: "tarife",
                columns: new[] { "anlage", "bis_laenge" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tarife",
                schema: "hafen");

            migrationBuilder.DropIndex(
                name: "ix_rechnungen_jahr_art_status",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.DropColumn(
                name: "art",
                schema: "finanzen",
                table: "rechnungen");

            migrationBuilder.CreateIndex(
                name: "ix_rechnungen_jahr_status",
                schema: "finanzen",
                table: "rechnungen",
                columns: new[] { "jahr", "status" });
        }
    }
}
