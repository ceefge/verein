using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootLogbuch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "logbuch_privat",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "oeffentlich",
                schema: "hafen",
                table: "boot_historie",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "boot_anhaenge",
                schema: "hafen",
                columns: table => new
                {
                    ereignis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boot_anhaenge", x => x.ereignis_id);
                    table.ForeignKey(
                        name: "fk_boot_anhaenge_boot_historie_ereignis_id",
                        column: x => x.ereignis_id,
                        principalSchema: "hafen",
                        principalTable: "boot_historie",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boot_anhaenge",
                schema: "hafen");

            migrationBuilder.DropColumn(
                name: "logbuch_privat",
                schema: "platform",
                table: "konten");

            migrationBuilder.DropColumn(
                name: "oeffentlich",
                schema: "hafen",
                table: "boot_historie");
        }
    }
}
