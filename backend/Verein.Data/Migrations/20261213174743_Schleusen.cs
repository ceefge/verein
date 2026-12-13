using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Schleusen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "schleusen_infos",
                schema: "tiden",
                columns: table => new
                {
                    schluessel = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ukw = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    telefon = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    zeiten = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    hinweis = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    quelle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    geprueft = table.Column<DateOnly>(type: "date", nullable: true),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schleusen_infos", x => x.schluessel);
                    table.ForeignKey(
                        name: "fk_schleusen_infos_konten_geaendert_von",
                        column: x => x.geaendert_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_schleusen_infos_geaendert_von",
                schema: "tiden",
                table: "schleusen_infos",
                column: "geaendert_von");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schleusen_infos",
                schema: "tiden");
        }
    }
}
