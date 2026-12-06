using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TurnCp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Each round's CP becomes one round-wide turn: gained as entered, lost
            // as the round's logged costs. Rounds with only logged costs get a record.
            migrationBuilder.Sql("""
                UPDATE "GameParticipants" p SET "Rounds" = coalesce((
                    SELECT jsonb_agg(
                        (coalesce(r.v, jsonb_build_object('RoundNumber', n.num, 'PrimaryScore', 0, 'Secondaries', '[]'::jsonb))
                            - 'CpGained' - 'CpSpent')
                        || jsonb_build_object('Turns', CASE WHEN g.gained > 0 OR l.lost > 0
                            THEN jsonb_build_array(jsonb_build_object('TurnOf', NULL, 'Gained', g.gained, 'Lost', l.lost))
                            ELSE '[]'::jsonb END)
                        ORDER BY n.num)
                    FROM (
                        SELECT (x ->> 'RoundNumber')::int AS num FROM jsonb_array_elements(p."Rounds") x
                        UNION
                        SELECT (a ->> 'RoundNumber')::int FROM jsonb_array_elements(p."Actions") a
                        WHERE coalesce((a ->> 'CpCost')::int, 0) > 0
                    ) n
                    LEFT JOIN LATERAL (
                        SELECT x AS v FROM jsonb_array_elements(p."Rounds") x
                        WHERE (x ->> 'RoundNumber')::int = n.num LIMIT 1
                    ) r ON true
                    CROSS JOIN LATERAL (SELECT coalesce((r.v ->> 'CpGained')::int, 0) AS gained) g
                    CROSS JOIN LATERAL (
                        SELECT coalesce(sum((a ->> 'CpCost')::int), 0) AS lost FROM jsonb_array_elements(p."Actions") a
                        WHERE (a ->> 'RoundNumber')::int = n.num
                    ) l
                ), '[]'::jsonb);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Older builds derive CP spent from logged costs, so only CP gained goes back.
            migrationBuilder.Sql("""
                UPDATE "GameParticipants" p SET "Rounds" = coalesce((
                    SELECT jsonb_agg(
                        (x - 'Turns') || jsonb_build_object(
                            'CpGained', coalesce((SELECT sum((t ->> 'Gained')::int) FROM jsonb_array_elements(x -> 'Turns') t), 0),
                            'CpSpent', 0)
                        ORDER BY i)
                    FROM jsonb_array_elements(p."Rounds") WITH ORDINALITY e(x, i)
                ), '[]'::jsonb);
                """);
        }
    }
}
