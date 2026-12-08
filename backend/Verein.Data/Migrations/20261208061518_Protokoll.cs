using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Protokoll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "anmeldesperren",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bis = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grund = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    aufgehoben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    aufgehoben_von = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anmeldesperren", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "protokoll",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    konto_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    konto_rolle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    objekt_typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    objekt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    objekt_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    bezug_typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    bezug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bezug2typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    bezug2id = table.Column<Guid>(type: "uuid", nullable: true),
                    aenderungen = table.Column<string>(type: "jsonb", nullable: true),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    vorgang_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_protokoll", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "protokoll_einstellungen",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    frist_anmeldungen_tage = table.Column<int>(type: "integer", nullable: false),
                    frist_aenderungen_tage = table.Column<int>(type: "integer", nullable: false),
                    frist_finanzen_jahre = table.Column<int>(type: "integer", nullable: false),
                    schwelle_kennwort = table.Column<int>(type: "integer", nullable: false),
                    schwelle_benutzer = table.Column<int>(type: "integer", nullable: false),
                    fenster_minuten = table.Column<int>(type: "integer", nullable: false),
                    sperre_konto_minuten = table.Column<int>(type: "integer", nullable: false),
                    sperre_ip_minuten = table.Column<int>(type: "integer", nullable: false),
                    ausnahme_ips = table.Column<List<string>>(type: "text[]", nullable: false),
                    hinweis_chat = table.Column<bool>(type: "boolean", nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_protokoll_einstellungen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rechtstexte",
                schema: "platform",
                columns: table => new
                {
                    art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    text = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false),
                    geaendert_von = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rechtstexte", x => x.art);
                });

            migrationBuilder.CreateIndex(
                name: "ix_anmeldesperren_art_schluessel_bis",
                schema: "platform",
                table: "anmeldesperren",
                columns: new[] { "art", "schluessel", "bis" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_bezug_typ_bezug_id_zeit",
                schema: "platform",
                table: "protokoll",
                columns: new[] { "bezug_typ", "bezug_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_bezug2typ_bezug2id_zeit",
                schema: "platform",
                table: "protokoll",
                columns: new[] { "bezug2typ", "bezug2id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_ip_art_zeit",
                schema: "platform",
                table: "protokoll",
                columns: new[] { "ip", "art", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_konto_id_zeit",
                schema: "platform",
                table: "protokoll",
                columns: new[] { "konto_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_objekt_name",
                schema: "platform",
                table: "protokoll",
                column: "objekt_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_objekt_typ_objekt_id_zeit",
                schema: "platform",
                table: "protokoll",
                columns: new[] { "objekt_typ", "objekt_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_text",
                schema: "platform",
                table: "protokoll",
                column: "text")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_protokoll_zeit",
                schema: "platform",
                table: "protokoll",
                column: "zeit",
                descending: new bool[0]);

            // Protokoll sehen: Admin, Vorstand und Geschäftsstelle (docs/PROTOKOLL.md, Entscheidung 1).
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'system.protokoll')
                WHERE (name IN ('Admin', 'Vorstand', 'Geschäftsstelle') OR 'system.benutzer' = ANY(rechte))
                  AND NOT ('system.protokoll' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'system.protokoll');");

            migrationBuilder.DropTable(
                name: "anmeldesperren",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "protokoll",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "protokoll_einstellungen",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "rechtstexte",
                schema: "platform");
        }
    }
}
