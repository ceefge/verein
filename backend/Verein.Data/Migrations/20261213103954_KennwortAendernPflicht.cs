using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class KennwortAendernPflicht : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "muss_kennwort_aendern",
                schema: "platform",
                table: "konten",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "kennwort_resets",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    konto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    verbraucht_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kennwort_resets", x => x.id);
                    table.ForeignKey(
                        name: "fk_kennwort_resets_konten_konto_id",
                        column: x => x.konto_id,
                        principalSchema: "platform",
                        principalTable: "konten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kennwort_resets_konto_id_erstellt_am",
                schema: "platform",
                table: "kennwort_resets",
                columns: new[] { "konto_id", "erstellt_am" });

            migrationBuilder.CreateIndex(
                name: "ix_kennwort_resets_token_hash",
                schema: "platform",
                table: "kennwort_resets",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kennwort_resets",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "muss_kennwort_aendern",
                schema: "platform",
                table: "konten");
        }
    }
}
