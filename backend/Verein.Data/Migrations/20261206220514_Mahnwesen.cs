using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Mahnwesen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mahnungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stufe = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geprueft_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    datum = table.Column<DateOnly>(type: "date", nullable: true),
                    frist = table.Column<DateOnly>(type: "date", nullable: true),
                    gebuehr = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    gebuehr_soll_id = table.Column<Guid>(type: "uuid", nullable: true),
                    versandweg = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    versendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    betrag = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    inhalt = table.Column<string>(type: "jsonb", nullable: true),
                    pdf = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mahnungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_mahnungen_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mahnungen_sollbuchungen_gebuehr_soll_id",
                        column: x => x.gebuehr_soll_id,
                        principalSchema: "finanzen",
                        principalTable: "sollbuchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mahnung_positionen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mahnung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sollbuchung_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mahnung_positionen", x => x.id);
                    table.ForeignKey(
                        name: "fk_mahnung_positionen_mahnungen_mahnung_id",
                        column: x => x.mahnung_id,
                        principalSchema: "finanzen",
                        principalTable: "mahnungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_mahnung_positionen_sollbuchungen_sollbuchung_id",
                        column: x => x.sollbuchung_id,
                        principalSchema: "finanzen",
                        principalTable: "sollbuchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mahnung_positionen_mahnung_id_sollbuchung_id",
                schema: "finanzen",
                table: "mahnung_positionen",
                columns: new[] { "mahnung_id", "sollbuchung_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mahnung_positionen_sollbuchung_id",
                schema: "finanzen",
                table: "mahnung_positionen",
                column: "sollbuchung_id");

            migrationBuilder.CreateIndex(
                name: "ix_mahnungen_gebuehr_soll_id",
                schema: "finanzen",
                table: "mahnungen",
                column: "gebuehr_soll_id");

            migrationBuilder.CreateIndex(
                name: "ix_mahnungen_mitglied_id",
                schema: "finanzen",
                table: "mahnungen",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_mahnungen_status_mitglied_id",
                schema: "finanzen",
                table: "mahnungen",
                columns: new[] { "status", "mitglied_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mahnung_positionen",
                schema: "finanzen");

            migrationBuilder.DropTable(
                name: "mahnungen",
                schema: "finanzen");
        }
    }
}
