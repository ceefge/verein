using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootPositionen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "positionen",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitfahrt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    breite = table.Column<double>(type: "double precision", nullable: false),
                    laenge = table.Column<double>(type: "double precision", nullable: false),
                    genauigkeit = table.Column<float>(type: "real", nullable: true),
                    fahrt = table.Column<float>(type: "real", nullable: true),
                    kurs = table.Column<float>(type: "real", nullable: true),
                    strecke = table.Column<float>(type: "real", nullable: false),
                    quelle = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_positionen", x => x.id);
                    table.ForeignKey(
                        name: "fk_positionen_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_positionen_mitfahrten_mitfahrt_id",
                        column: x => x.mitfahrt_id,
                        principalSchema: "hafen",
                        principalTable: "mitfahrten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_positionen_boot_id_zeit",
                schema: "hafen",
                table: "positionen",
                columns: new[] { "boot_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_positionen_mitfahrt_id_zeit",
                schema: "hafen",
                table: "positionen",
                columns: new[] { "mitfahrt_id", "zeit" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "positionen",
                schema: "hafen");
        }
    }
}
