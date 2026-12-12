using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class BootBootsart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "art",
                schema: "hafen",
                table: "boote",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "SegelKiel");

            // Übernahme aus „Kiel“ und dem freien Typ-Text (beste Schätzung; Eigner können es korrigieren).
            migrationBuilder.Sql("""
                UPDATE hafen.boote SET art = CASE
                    WHEN typ ILIKE '%katamaran%' THEN 'Katamaran'
                    WHEN typ ILIKE '%trimaran%' THEN 'Trimaran'
                    WHEN typ ILIKE '%hausboot%' THEN 'Hausboot'
                    WHEN typ ILIKE '%motor%' OR typ ILIKE '%linssen%' THEN CASE WHEN kiel THEN 'MotorVerdraenger' ELSE 'MotorGleiter' END
                    WHEN kiel THEN 'SegelKiel'
                    ELSE 'SegelSchwert' END;
                """);

            migrationBuilder.DropColumn(
                name: "kiel",
                schema: "hafen",
                table: "boote");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "kiel",
                schema: "hafen",
                table: "boote",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE hafen.boote SET kiel = art IN ('SegelKiel', 'MotorVerdraenger');");

            migrationBuilder.DropColumn(
                name: "art",
                schema: "hafen",
                table: "boote");
        }
    }
}
