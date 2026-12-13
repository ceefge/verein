using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class KassenbuchBelege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "belege",
                schema: "kassenbuch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    buchung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dateiname = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    groesse = table.Column<int>(type: "integer", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    hochgeladen_von = table.Column<Guid>(type: "uuid", nullable: true),
                    hochgeladen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_belege", x => x.id);
                    table.ForeignKey(
                        name: "fk_belege_buchungen_buchung_id",
                        column: x => x.buchung_id,
                        principalSchema: "kassenbuch",
                        principalTable: "buchungen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_belege_konten_hochgeladen_von",
                        column: x => x.hochgeladen_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_belege_buchung_id",
                schema: "kassenbuch",
                table: "belege",
                column: "buchung_id");

            migrationBuilder.CreateIndex(
                name: "ix_belege_hochgeladen_von",
                schema: "kassenbuch",
                table: "belege",
                column: "hochgeladen_von");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "belege",
                schema: "kassenbuch");
        }
    }
}
