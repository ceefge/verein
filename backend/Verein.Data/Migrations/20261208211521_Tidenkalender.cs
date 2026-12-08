using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Tidenkalender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "tiden");

            migrationBuilder.CreateTable(
                name: "astro",
                schema: "tiden",
                columns: table => new
                {
                    pegel_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cm = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_astro", x => new { x.pegel_id, x.zeit });
                });

            migrationBuilder.CreateTable(
                name: "pegel",
                schema: "tiden",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    revier = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    pegel_nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    skn_ueber_pnp_cm = table.Column<double>(type: "double precision", nullable: true),
                    mthw_cm = table.Column<double>(type: "double precision", nullable: true),
                    mtnw_cm = table.Column<double>(type: "double precision", nullable: true),
                    bsh_ereignisse = table.Column<string>(type: "jsonb", nullable: true),
                    bsh_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    bsh_stand = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modell = table.Column<string>(type: "jsonb", nullable: true),
                    modell_quelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    modell_stand = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fehler = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pegel", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "astro",
                schema: "tiden");

            migrationBuilder.DropTable(
                name: "pegel",
                schema: "tiden");
        }
    }
}
