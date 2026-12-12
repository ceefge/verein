using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "admin_entfernt",
                schema: "chat",
                table: "nachrichten",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ausgeblendet",
                schema: "chat",
                table: "nachrichten",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ausgeblendet_von",
                schema: "chat",
                table: "nachrichten",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grund",
                schema: "chat",
                table: "nachrichten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ausgeblendet",
                schema: "chat",
                table: "nachricht_anhaenge",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ausgeblendet_von",
                schema: "chat",
                table: "nachricht_anhaenge",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grund",
                schema: "chat",
                table: "nachricht_anhaenge",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "moderator",
                schema: "chat",
                table: "kanal_mitglieder",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "erstellt_von",
                schema: "chat",
                table: "kanaele",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "inaktiv",
                schema: "chat",
                table: "kanaele",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_nachrichten_ausgeblendet",
                schema: "chat",
                table: "nachrichten",
                column: "ausgeblendet",
                filter: "ausgeblendet IS NOT NULL");

            // Bisherige Moderatoren: im Direktkanal beide, im Terminkanal wer den Termin angelegt hat.
            migrationBuilder.Sql("""
                UPDATE chat.kanal_mitglieder m SET moderator = TRUE
                FROM chat.kanaele k WHERE k.id = m.kanal_id AND k.art = 3;
                UPDATE chat.kanal_mitglieder m SET moderator = TRUE
                FROM chat.kanaele k JOIN events.termine t ON t.id = k.bezug_id
                WHERE k.id = m.kanal_id AND k.art = 2 AND t.erstellt_von = m.konto_id;
                UPDATE platform.rollen SET rechte = array_append(rechte, 'chat.verwalten')
                WHERE (name = 'Admin' OR 'system.benutzer' = ANY(rechte)) AND NOT ('chat.verwalten' = ANY(rechte));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'chat.verwalten');");

            migrationBuilder.DropIndex(
                name: "ix_nachrichten_ausgeblendet",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "admin_entfernt",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "ausgeblendet",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "ausgeblendet_von",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "grund",
                schema: "chat",
                table: "nachrichten");

            migrationBuilder.DropColumn(
                name: "ausgeblendet",
                schema: "chat",
                table: "nachricht_anhaenge");

            migrationBuilder.DropColumn(
                name: "ausgeblendet_von",
                schema: "chat",
                table: "nachricht_anhaenge");

            migrationBuilder.DropColumn(
                name: "grund",
                schema: "chat",
                table: "nachricht_anhaenge");

            migrationBuilder.DropColumn(
                name: "moderator",
                schema: "chat",
                table: "kanal_mitglieder");

            migrationBuilder.DropColumn(
                name: "erstellt_von",
                schema: "chat",
                table: "kanaele");

            migrationBuilder.DropColumn(
                name: "inaktiv",
                schema: "chat",
                table: "kanaele");
        }
    }
}
