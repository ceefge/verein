using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Vereinsboote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "eigner_id",
                schema: "hafen",
                table: "boote",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<bool>(
                name: "vereinsboot",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "bootsleute",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rolle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bootsleute", x => x.id);
                    table.ForeignKey(
                        name: "fk_bootsleute_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_bootsleute_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "schaeden",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    titel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    beschreibung = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gemeldet_von = table.Column<Guid>(type: "uuid", nullable: true),
                    gemeldet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erledigt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schaeden", x => x.id);
                    table.ForeignKey(
                        name: "fk_schaeden_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_schaeden_konten_gemeldet_von",
                        column: x => x.gemeldet_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "boot_historie",
                schema: "hafen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    schaden_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boot_historie", x => x.id);
                    table.ForeignKey(
                        name: "fk_boot_historie_boote_boot_id",
                        column: x => x.boot_id,
                        principalSchema: "hafen",
                        principalTable: "boote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boot_historie_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_boot_historie_schaeden_schaden_id",
                        column: x => x.schaden_id,
                        principalSchema: "hafen",
                        principalTable: "schaeden",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_boot_historie_boot_id_zeit",
                schema: "hafen",
                table: "boot_historie",
                columns: new[] { "boot_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_boot_historie_konto_id",
                schema: "hafen",
                table: "boot_historie",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_boot_historie_schaden_id",
                schema: "hafen",
                table: "boot_historie",
                column: "schaden_id");

            migrationBuilder.CreateIndex(
                name: "ix_bootsleute_boot_id",
                schema: "hafen",
                table: "bootsleute",
                column: "boot_id");

            migrationBuilder.CreateIndex(
                name: "ix_bootsleute_mitglied_id",
                schema: "hafen",
                table: "bootsleute",
                column: "mitglied_id");

            migrationBuilder.CreateIndex(
                name: "ix_schaeden_boot_id_status",
                schema: "hafen",
                table: "schaeden",
                columns: new[] { "boot_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_schaeden_gemeldet_von",
                schema: "hafen",
                table: "schaeden",
                column: "gemeldet_von");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boot_historie",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "bootsleute",
                schema: "hafen");

            migrationBuilder.DropTable(
                name: "schaeden",
                schema: "hafen");

            migrationBuilder.DropColumn(
                name: "vereinsboot",
                schema: "hafen",
                table: "boote");

            migrationBuilder.AlterColumn<Guid>(
                name: "eigner_id",
                schema: "hafen",
                table: "boote",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
