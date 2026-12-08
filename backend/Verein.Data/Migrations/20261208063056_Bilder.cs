using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Bilder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bilder",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    objekt_typ = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    objekt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false),
                    vorschau = table.Column<byte[]>(type: "bytea", nullable: false),
                    mime_typ = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    breite = table.Column<int>(type: "integer", nullable: false),
                    hoehe = table.Column<int>(type: "integer", nullable: false),
                    hauptbild = table.Column<bool>(type: "boolean", nullable: false),
                    unterschrift = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    hochgeladen_von = table.Column<Guid>(type: "uuid", nullable: true),
                    hochgeladen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bilder", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bilder_objekt_typ_objekt_id",
                schema: "platform",
                table: "bilder",
                columns: new[] { "objekt_typ", "objekt_id" });

            // Bilder von Vereinsbooten pflegen / unpassende Bilder entfernen: Admin, Vorstand, Geschäftsstelle.
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'bilder.verwalten')
                WHERE (name IN ('Admin', 'Vorstand', 'Geschäftsstelle') OR 'system.benutzer' = ANY(rechte))
                  AND NOT ('bilder.verwalten' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'bilder.verwalten');");

            migrationBuilder.DropTable(
                name: "bilder",
                schema: "platform");
        }
    }
}
