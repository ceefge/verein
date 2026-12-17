using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verein.Data.Migrations
{
    /// <inheritdoc />
    public partial class Liegezeit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "bis",
                schema: "hafen",
                table: "positionen",
                type: "timestamp with time zone",
                nullable: true);

            // Vorhandene Punkte zusammenfassen: Punkte derselben Fahrt näher als 15 m (bzw. ihre GPS-Genauigkeit) am vorigen
            // gespeicherten Punkt waren Lebenszeichen im Liegen – sie verlängern dessen Liegezeit und entfallen; die Strecke des
            // nächsten Punktes zählt dann vom Liegepunkt aus (Lücken ab 30 Minuten zählen nicht).
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                  r record;
                  a_id bigint; a_boot uuid; a_mf uuid; a_b double precision; a_l double precision; a_ende timestamptz;
                  d double precision;
                BEGIN
                  FOR r IN SELECT id, boot_id, mitfahrt_id, zeit, breite, laenge, genauigkeit FROM hafen.positionen ORDER BY boot_id, zeit LOOP
                    IF a_id IS NOT NULL AND a_boot = r.boot_id THEN
                      d := 2 * 6371000 * asin(least(1, sqrt(power(sin(radians(r.breite - a_b) / 2), 2)
                             + cos(radians(a_b)) * cos(radians(r.breite)) * power(sin(radians(r.laenge - a_l) / 2), 2))));
                      IF d < greatest(15, coalesce(r.genauigkeit, 0)) THEN
                        IF a_mf IS NOT DISTINCT FROM r.mitfahrt_id THEN
                          UPDATE hafen.positionen SET bis = r.zeit WHERE id = a_id;
                          DELETE FROM hafen.positionen WHERE id = r.id;
                          a_ende := r.zeit;
                          CONTINUE;
                        END IF;
                        UPDATE hafen.positionen SET strecke = 0 WHERE id = r.id;
                      ELSE
                        UPDATE hafen.positionen SET strecke = CASE WHEN r.zeit - a_ende < interval '30 minutes' THEN d ELSE 0 END
                        WHERE id = r.id;
                      END IF;
                    END IF;
                    a_id := r.id; a_boot := r.boot_id; a_mf := r.mitfahrt_id; a_b := r.breite; a_l := r.laenge; a_ende := r.zeit;
                  END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bis",
                schema: "hafen",
                table: "positionen");
        }
    }
}
