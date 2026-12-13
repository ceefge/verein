using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class KassenbuchKategorienFestschreibung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Kategorien als Tabelle (vorher feste Aufzählung): Vorgaben mit festen IDs wie KassenKategorie.Standard().
            migrationBuilder.CreateTable(
                name: "kategorien",
                schema: "kassenbuch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    system = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kategorien", x => x.id);
                });

            migrationBuilder.Sql("""
                INSERT INTO kassenbuch.kategorien (id, art, name, reihenfolge, aktiv, system) VALUES
                    ('0b1d6a5e-0000-4000-8000-000000000001', 'Einnahme', 'Anfangsbestand', 0, true, true),
                    ('0b1d6a5e-0000-4000-8000-000000000011', 'Einnahme', 'Getränke', 1, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000012', 'Einnahme', 'Verkauf Kleidung', 2, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000013', 'Einnahme', 'Verkauf Stander/Abzeichen', 3, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000014', 'Einnahme', 'Kurse/Ausbildung', 4, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000015', 'Einnahme', 'Gebühren', 5, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000016', 'Einnahme', 'Spenden', 6, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000017', 'Einnahme', 'Bank (Abhebung)', 7, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000018', 'Einnahme', 'Sonstiges', 8, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000021', 'Ausgabe', 'Material', 1, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000022', 'Ausgabe', 'Getränke/Einkauf', 2, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000023', 'Ausgabe', 'Gebühren', 3, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000024', 'Ausgabe', 'Bank (Einzahlung)', 4, true, false),
                    ('0b1d6a5e-0000-4000-8000-000000000025', 'Ausgabe', 'Sonstiges', 5, true, false)
                ON CONFLICT DO NOTHING;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "kategorie_id",
                schema: "kassenbuch",
                table: "buchungen",
                type: "uuid",
                nullable: true);

            // Bestehende Buchungen zuordnen (nach Art und alter Kategorie); was nicht passt, landet unter „Sonstiges“.
            migrationBuilder.Sql("""
                UPDATE kassenbuch.buchungen SET kategorie_id = (CASE
                    WHEN kategorie = 'Anfangsbestand' THEN '0b1d6a5e-0000-4000-8000-000000000001'
                    WHEN art = 'Einnahme' AND kategorie = 'Getraenke' THEN '0b1d6a5e-0000-4000-8000-000000000011'
                    WHEN art = 'Einnahme' AND kategorie = 'Gebuehren' THEN '0b1d6a5e-0000-4000-8000-000000000015'
                    WHEN art = 'Einnahme' AND kategorie = 'Spenden' THEN '0b1d6a5e-0000-4000-8000-000000000016'
                    WHEN art = 'Einnahme' AND kategorie = 'Bank' THEN '0b1d6a5e-0000-4000-8000-000000000017'
                    WHEN art = 'Einnahme' THEN '0b1d6a5e-0000-4000-8000-000000000018'
                    WHEN kategorie = 'Material' THEN '0b1d6a5e-0000-4000-8000-000000000021'
                    WHEN kategorie = 'Getraenke' THEN '0b1d6a5e-0000-4000-8000-000000000022'
                    WHEN kategorie = 'Gebuehren' THEN '0b1d6a5e-0000-4000-8000-000000000023'
                    WHEN kategorie = 'Bank' THEN '0b1d6a5e-0000-4000-8000-000000000024'
                    ELSE '0b1d6a5e-0000-4000-8000-000000000025' END)::uuid;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "kategorie_id",
                schema: "kassenbuch",
                table: "buchungen",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "kategorie",
                schema: "kassenbuch",
                table: "buchungen");

            migrationBuilder.CreateTable(
                name: "festschreibungen",
                schema: "kassenbuch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: false),
                    erfasst_von = table.Column<Guid>(type: "uuid", nullable: true),
                    erfasst_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_festschreibungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_festschreibungen_konten_erfasst_von",
                        column: x => x.erfasst_von,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_buchungen_kategorie_id",
                schema: "kassenbuch",
                table: "buchungen",
                column: "kategorie_id");

            migrationBuilder.CreateIndex(
                name: "ix_festschreibungen_bis",
                schema: "kassenbuch",
                table: "festschreibungen",
                column: "bis");

            migrationBuilder.CreateIndex(
                name: "ix_festschreibungen_erfasst_von",
                schema: "kassenbuch",
                table: "festschreibungen",
                column: "erfasst_von");

            migrationBuilder.CreateIndex(
                name: "ix_kategorien_art_name",
                schema: "kassenbuch",
                table: "kategorien",
                columns: new[] { "art", "name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_buchungen_kassen_kategorien_kategorie_id",
                schema: "kassenbuch",
                table: "buchungen",
                column: "kategorie_id",
                principalSchema: "kassenbuch",
                principalTable: "kategorien",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kategorie",
                schema: "kassenbuch",
                table: "buchungen",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Sonstiges");

            migrationBuilder.Sql("""
                UPDATE kassenbuch.buchungen SET kategorie = CASE
                    WHEN kategorie_id = '0b1d6a5e-0000-4000-8000-000000000001' THEN 'Anfangsbestand'
                    WHEN kategorie_id IN ('0b1d6a5e-0000-4000-8000-000000000011', '0b1d6a5e-0000-4000-8000-000000000022') THEN 'Getraenke'
                    WHEN kategorie_id IN ('0b1d6a5e-0000-4000-8000-000000000015', '0b1d6a5e-0000-4000-8000-000000000023') THEN 'Gebuehren'
                    WHEN kategorie_id = '0b1d6a5e-0000-4000-8000-000000000016' THEN 'Spenden'
                    WHEN kategorie_id IN ('0b1d6a5e-0000-4000-8000-000000000017', '0b1d6a5e-0000-4000-8000-000000000024') THEN 'Bank'
                    WHEN kategorie_id = '0b1d6a5e-0000-4000-8000-000000000021' THEN 'Material'
                    ELSE 'Sonstiges' END;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_buchungen_kassen_kategorien_kategorie_id",
                schema: "kassenbuch",
                table: "buchungen");

            migrationBuilder.DropIndex(
                name: "ix_buchungen_kategorie_id",
                schema: "kassenbuch",
                table: "buchungen");

            migrationBuilder.DropColumn(
                name: "kategorie_id",
                schema: "kassenbuch",
                table: "buchungen");

            migrationBuilder.DropTable(
                name: "festschreibungen",
                schema: "kassenbuch");

            migrationBuilder.DropTable(
                name: "kategorien",
                schema: "kassenbuch");
        }
    }
}
