using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StatLinesAndGameDetachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detachments",
                table: "GameParticipants",
                type: "jsonb",
                nullable: true);

            migrationBuilder.Sql("""UPDATE "GameParticipants" SET "Detachments" = '[]'::jsonb;""");

            // A datasheet's unnamed stat line becomes its first stat line, unnamed.
            migrationBuilder.Sql($"""
                UPDATE "ListEntries" SET "Datasheet" = {Merged("\"Datasheet\"")}
                WHERE jsonb_typeof("Datasheet") = 'object' AND "Datasheet" ? 'Stats';
                """);
            migrationBuilder.Sql($"""
                UPDATE "LoadoutPresets" SET "Datasheet" = {Merged("\"Datasheet\"")}
                WHERE jsonb_typeof("Datasheet") = 'object' AND "Datasheet" ? 'Stats';
                """);
            migrationBuilder.Sql($$"""
                UPDATE "GameParticipants" SET "Units" = (
                    SELECT jsonb_agg(
                        CASE WHEN jsonb_typeof(u -> 'Datasheet') = 'object' AND (u -> 'Datasheet') ? 'Stats'
                            THEN jsonb_set(u, '{Datasheet}', {{Merged("(u -> 'Datasheet')")}})
                            ELSE u END
                        ORDER BY i)
                    FROM jsonb_array_elements("Units") WITH ORDINALITY AS t(u, i))
                WHERE jsonb_typeof("Units") = 'array' AND jsonb_array_length("Units") > 0;
                """);
        }

        // The sheet without its Stats key, with those stats as a leading unnamed line when there were any.
        private static string Merged(string sheet) => $"""
            CASE WHEN jsonb_array_length(coalesce({sheet} -> 'Stats', '[]'::jsonb)) > 0
                THEN ({sheet} - 'Stats') || jsonb_build_object('StatLines',
                    jsonb_build_array(jsonb_build_object('Name', '', 'Stats', {sheet} -> 'Stats'))
                    || coalesce({sheet} -> 'StatLines', '[]'::jsonb))
                ELSE {sheet} - 'Stats' END
            """;

        // Stat lines stay merged: older builds read a missing Stats key as no stats.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Detachments",
                table: "GameParticipants");
        }
    }
}
