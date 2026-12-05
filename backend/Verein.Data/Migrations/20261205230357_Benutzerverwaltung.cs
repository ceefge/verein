using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Benutzerverwaltung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "gesperrt",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Neues Recht für die Benutzerverwaltung: alle Rollen, die Module verwalten dürfen (Admin), bekommen es mit.
            migrationBuilder.Sql(
                "UPDATE platform.rollen SET rechte = array_append(rechte, 'system.benutzer') " +
                "WHERE 'system.module' = ANY(rechte) AND NOT ('system.benutzer' = ANY(rechte));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE platform.rollen SET rechte = array_remove(rechte, 'system.benutzer');");
            migrationBuilder.DropColumn(
                name: "gesperrt",
                schema: "platform",
                table: "konten");
        }
    }
}
