using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Orte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "orte",
                schema: "tiden",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kategorie = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    breite = table.Column<double>(type: "double precision", nullable: false),
                    laenge = table.Column<double>(type: "double precision", nullable: false),
                    oeffentlich = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orte", x => x.id);
                    table.ForeignKey(
                        name: "fk_orte_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ort_eintraege",
                schema: "tiden",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ort_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    sterne = table.Column<int>(type: "integer", nullable: true),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    boot_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bearbeitet = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ort_eintraege", x => x.id);
                    table.ForeignKey(
                        name: "fk_ort_eintraege_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_ort_eintraege_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ort_eintraege_orte_ort_id",
                        column: x => x.ort_id,
                        principalSchema: "tiden",
                        principalTable: "orte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ort_fotos",
                schema: "tiden",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    eintrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ort_fotos", x => x.id);
                    table.ForeignKey(
                        name: "fk_ort_fotos_ort_eintraege_eintrag_id",
                        column: x => x.eintrag_id,
                        principalSchema: "tiden",
                        principalTable: "ort_eintraege",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ort_eintraege_boot_id",
                schema: "tiden",
                table: "ort_eintraege",
                column: "boot_id");

            migrationBuilder.CreateIndex(
                name: "ix_ort_eintraege_konto_id",
                schema: "tiden",
                table: "ort_eintraege",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_ort_eintraege_ort_id_zeit",
                schema: "tiden",
                table: "ort_eintraege",
                columns: new[] { "ort_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_ort_fotos_eintrag_id_nr",
                schema: "tiden",
                table: "ort_fotos",
                columns: new[] { "eintrag_id", "nr" });

            migrationBuilder.CreateIndex(
                name: "ix_orte_konto_id",
                schema: "tiden",
                table: "orte",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_orte_oeffentlich_konto_id",
                schema: "tiden",
                table: "orte",
                columns: new[] { "oeffentlich", "konto_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ort_fotos",
                schema: "tiden");

            migrationBuilder.DropTable(
                name: "ort_eintraege",
                schema: "tiden");

            migrationBuilder.DropTable(
                name: "orte",
                schema: "tiden");
        }
    }
}
