using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootHaftpflicht : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "atis",
                schema: "hafen",
                table: "boote",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "baujahr",
                schema: "hafen",
                table: "boote",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "eni",
                schema: "hafen",
                table: "boote",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "gaspruefung_bis",
                schema: "hafen",
                table: "boote",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "masthoehe",
                schema: "hafen",
                table: "boote",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mmsi",
                schema: "hafen",
                table: "boote",
                type: "character varying(9)",
                maxLength: 9,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "rufzeichen",
                schema: "hafen",
                table: "boote",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "segelnummer",
                schema: "hafen",
                table: "boote",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "werft",
                schema: "hafen",
                table: "boote",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "versicherungen",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    versicherer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    policennummer = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    datei = table.Column<byte[]>(type: "bytea", nullable: true),
                    mime_typ = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hochgeladen_von = table.Column<Guid>(type: "uuid", nullable: true),
                    hochgeladen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    geprueft_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_versicherungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_versicherungen_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_versicherungen_boot_id_hochgeladen_am",
                schema: "hafen",
                table: "versicherungen",
                columns: new[] { "boot_id", "hochgeladen_am" });
                    // Haftpflicht prüfen dürfen zunächst Admin, Vorstand, Hafenwart und Geschäftsstelle (in der Benutzerverwaltung anpassbar).
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'versicherung.pruefen')
                WHERE name IN ('Admin', 'Vorstand', 'Hafenwart', 'Geschäftsstelle') AND NOT ('versicherung.pruefen' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'versicherung.pruefen');");

            migrationBuilder.DropTable(
                name: "versicherungen",
                schema: "hafen");

            migrationBuilder.DropColumn(
                name: "atis",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "baujahr",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "eni",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "gaspruefung_bis",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "masthoehe",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "mmsi",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "rufzeichen",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "segelnummer",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "werft",
                schema: "hafen",
                table: "boote");
        }
    }
}
