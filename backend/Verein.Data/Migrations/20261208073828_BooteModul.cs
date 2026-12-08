using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BooteModul : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Boote als eigenes Modul: wer bisher den Hafen lesen/bearbeiten durfte, darf das auch mit allen Bootsdaten.
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_append(rechte, 'boote.lesen')
                WHERE 'hafen.lesen' = ANY(rechte) AND NOT ('boote.lesen' = ANY(rechte));
                UPDATE platform.rollen SET rechte = array_append(rechte, 'boote.bearbeiten')
                WHERE 'hafen.bearbeiten' = ANY(rechte) AND NOT ('boote.bearbeiten' = ANY(rechte));
                UPDATE platform.rollen SET rechte = array_append(rechte, 'hafen.lesen')
                WHERE name = 'Mitglied' AND NOT ('hafen.lesen' = ANY(rechte));
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE platform.rollen SET rechte = array_remove(rechte, 'hafen.lesen') WHERE name = 'Mitglied';
                UPDATE platform.rollen SET rechte = array_remove(array_remove(rechte, 'boote.lesen'), 'boote.bearbeiten');
                """);

        }
    }
}
