using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootBeschreibungDateien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "beschreibung",
                schema: "hafen",
                table: "boote",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "beschreibung_oeffentlich",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "gasanlage",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE hafen.boote SET gasanlage = TRUE WHERE gaspruefung_bis IS NOT NULL;");

            migrationBuilder.CreateTable(
                name: "boot_dateien",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    groesse = table.Column<int>(type: "integer", nullable: false),
                    oeffentlich = table.Column<bool>(type: "boolean", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    hochgeladen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boot_dateien", x => x.id);
                    table.ForeignKey(
                        name: "fk_boot_dateien_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boot_dateien_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_boot_dateien_boot_id_art",
                schema: "hafen",
                table: "boot_dateien",
                columns: new[] { "boot_id", "art" });

            migrationBuilder.CreateIndex(
                name: "ix_boot_dateien_konto_id",
                schema: "hafen",
                table: "boot_dateien",
                column: "konto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boot_dateien",
                schema: "hafen");

            migrationBuilder.DropColumn(
                name: "beschreibung",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "beschreibung_oeffentlich",
                schema: "hafen",
                table: "boote");

            migrationBuilder.DropColumn(
                name: "gasanlage",
                schema: "hafen",
                table: "boote");
        }
    }
}
