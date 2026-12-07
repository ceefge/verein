using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class MahnEinstellungen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mahn_einstellungen",
                schema: "finanzen",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    karenz_tage = table.Column<int>(type: "integer", nullable: false),
                    abstand_tage = table.Column<int>(type: "integer", nullable: false),
                    frist_tage = table.Column<int>(type: "integer", nullable: false),
                    gebuehr1 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    gebuehr2 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    gebuehr3 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    text1 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    text2 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    text3 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mahn_einstellungen", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mahn_einstellungen",
                schema: "finanzen");
        }
    }
}
