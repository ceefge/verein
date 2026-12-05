using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "events");

            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.EnsureSchema(
                name: "mitglieder");

            migrationBuilder.EnsureSchema(
                name: "chat");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "gruppen",
                schema: "mitglieder",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    beschreibung = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gruppen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kanaele",
                schema: "chat",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bezug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    archiviert = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kanaele", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "konten",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zuletzt_aktiv = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_konten", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "module_einstellungen",
                schema: "platform",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_module_einstellungen", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "rollen",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    rechte = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rollen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "termine",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    titel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    beschreibung = table.Column<string>(type: "text", nullable: false),
                    ort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    beginn = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ende = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ganztags = table.Column<bool>(type: "boolean", nullable: false),
                    kategorie = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    sichtbarkeit = table.Column<int>(type: "integer", nullable: false),
                    gruppe_id = table.Column<Guid>(type: "uuid", nullable: true),
                    anmeldung_moeglich = table.Column<bool>(type: "boolean", nullable: false),
                    teilnehmerlimit = table.Column<int>(type: "integer", nullable: true),
                    anmeldeschluss = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    serie_id = table.Column<Guid>(type: "uuid", nullable: true),
                    abgesagt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_von = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_termine", x => x.id);
                    table.ForeignKey(
                        name: "fk_termine_gruppen_gruppe_id",
                        column: x => x.gruppe_id,
                        principalSchema: "mitglieder",
                        principalTable: "gruppen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "auth_tokens",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<int>(type: "integer", nullable: false),
                    token_hash = table.Column<string>(type: "text", nullable: false),
                    family_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auth_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_auth_tokens_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "kanal_mitglieder",
                schema: "chat",
                columns: table => new
                {
                    kanal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zuletzt_gelesen = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kanal_mitglieder", x => new { x.kanal_id, x.konto_id });
                    table.ForeignKey(
                        name: "fk_kanal_mitglieder_kanaele_kanal_id",
                        column: x => x.kanal_id,
                        principalSchema: "chat",
                        principalTable: "kanaele",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_kanal_mitglieder_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mitglieder",
                schema: "mitglieder",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mitgliedsnummer = table.Column<int>(type: "integer", nullable: false),
                    vorname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    nachname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    geburtsdatum = table.Column<DateOnly>(type: "date", nullable: true),
                    strasse = table.Column<string>(type: "text", nullable: false),
                    plz = table.Column<string>(type: "text", nullable: false),
                    ort = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    telefon = table.Column<string>(type: "text", nullable: false),
                    eintritt = table.Column<DateOnly>(type: "date", nullable: false),
                    austritt = table.Column<DateOnly>(type: "date", nullable: true),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mitglieder", x => x.id);
                    table.ForeignKey(
                        name: "fk_mitglieder_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "nachrichten",
                schema: "chat",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kanal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    erstellt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geloescht = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nachrichten", x => x.id);
                    table.ForeignKey(
                        name: "fk_nachrichten_kanaele_kanal_id",
                        column: x => x.kanal_id,
                        principalSchema: "chat",
                        principalTable: "kanaele",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_nachrichten_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "konto_rollen",
                schema: "platform",
                columns: table => new
                {
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rolle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_konto_rollen", x => new { x.konto_id, x.rolle_id });
                    table.ForeignKey(
                        name: "fk_konto_rollen_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_konto_rollen_rollen_rolle_id",
                        column: x => x.rolle_id,
                        principalSchema: "platform",
                        principalTable: "rollen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "anmeldungen",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    termin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    kommentar = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    zeitpunkt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anmeldungen", x => x.id);
                    table.ForeignKey(
                        name: "fk_anmeldungen_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_anmeldungen_termine_termin_id",
                        column: x => x.termin_id,
                        principalSchema: "events",
                        principalTable: "termine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gruppen_zugehoerigkeiten",
                schema: "mitglieder",
                columns: table => new
                {
                    mitglied_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gruppe_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gruppen_zugehoerigkeiten", x => new { x.mitglied_id, x.gruppe_id });
                    table.ForeignKey(
                        name: "fk_gruppen_zugehoerigkeiten_gruppen_gruppe_id",
                        column: x => x.gruppe_id,
                        principalSchema: "mitglieder",
                        principalTable: "gruppen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gruppen_zugehoerigkeiten_mitglieder_mitglied_id",
                        column: x => x.mitglied_id,
                        principalSchema: "mitglieder",
                        principalTable: "mitglieder",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_anmeldungen_konto_id",
                schema: "events",
                table: "anmeldungen",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_anmeldungen_termin_id_konto_id",
                schema: "events",
                table: "anmeldungen",
                columns: new[] { "termin_id", "konto_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_auth_tokens_konto_id",
                schema: "platform",
                table: "auth_tokens",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_auth_tokens_token_hash",
                schema: "platform",
                table: "auth_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gruppen_name",
                schema: "mitglieder",
                table: "gruppen",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gruppen_zugehoerigkeiten_gruppe_id",
                schema: "mitglieder",
                table: "gruppen_zugehoerigkeiten",
                column: "gruppe_id");

            migrationBuilder.CreateIndex(
                name: "ix_kanaele_art_bezug_id",
                schema: "chat",
                table: "kanaele",
                columns: new[] { "art", "bezug_id" });

            migrationBuilder.CreateIndex(
                name: "ix_kanal_mitglieder_konto_id",
                schema: "chat",
                table: "kanal_mitglieder",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_konten_email",
                schema: "platform",
                table: "konten",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_konto_rollen_rolle_id",
                schema: "platform",
                table: "konto_rollen",
                column: "rolle_id");

            migrationBuilder.CreateIndex(
                name: "ix_mitglieder_konto_id",
                schema: "mitglieder",
                table: "mitglieder",
                column: "konto_id",
                unique: true,
                filter: "konto_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_mitglieder_mitgliedsnummer",
                schema: "mitglieder",
                table: "mitglieder",
                column: "mitgliedsnummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mitglieder_nachname_vorname",
                schema: "mitglieder",
                table: "mitglieder",
                columns: new[] { "nachname", "vorname" })
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops", "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_nachrichten_kanal_id_id",
                schema: "chat",
                table: "nachrichten",
                columns: new[] { "kanal_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_nachrichten_konto_id",
                schema: "chat",
                table: "nachrichten",
                column: "konto_id");

            migrationBuilder.CreateIndex(
                name: "ix_rollen_name",
                schema: "platform",
                table: "rollen",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_termine_beginn_ende",
                schema: "events",
                table: "termine",
                columns: new[] { "beginn", "ende" });

            migrationBuilder.CreateIndex(
                name: "ix_termine_gruppe_id",
                schema: "events",
                table: "termine",
                column: "gruppe_id");

            migrationBuilder.CreateIndex(
                name: "ix_termine_serie_id",
                schema: "events",
                table: "termine",
                column: "serie_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anmeldungen",
                schema: "events");

            migrationBuilder.DropTable(
                name: "auth_tokens",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "gruppen_zugehoerigkeiten",
                schema: "mitglieder");

            migrationBuilder.DropTable(
                name: "kanal_mitglieder",
                schema: "chat");

            migrationBuilder.DropTable(
                name: "konto_rollen",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "module_einstellungen",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "nachrichten",
                schema: "chat");

            migrationBuilder.DropTable(
                name: "termine",
                schema: "events");

            migrationBuilder.DropTable(
                name: "mitglieder",
                schema: "mitglieder");

            migrationBuilder.DropTable(
                name: "rollen",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "kanaele",
                schema: "chat");

            migrationBuilder.DropTable(
                name: "gruppen",
                schema: "mitglieder");

            migrationBuilder.DropTable(
                name: "konten",
                schema: "platform");
        }
    }
}
