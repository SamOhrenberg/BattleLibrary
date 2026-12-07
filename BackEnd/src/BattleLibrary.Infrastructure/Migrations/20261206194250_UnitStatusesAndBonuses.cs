using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UnitStatusesAndBonuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Bonuses",
                table: "GameParticipants",
                type: "jsonb",
                nullable: true);

            migrationBuilder.Sql("""UPDATE "GameParticipants" SET "Bonuses" = '[]'::jsonb;""");

            // Existing units have no statuses and no action was refunded.
            migrationBuilder.Sql($"""
                UPDATE "GameParticipants" p SET "Units" = {Each("\"Units\"", "{\"Statuses\": []}")}
                WHERE jsonb_array_length(p."Units") > 0;
                """);
            migrationBuilder.Sql($"""
                UPDATE "GameParticipants" p SET "Actions" = {Each("\"Actions\"", "{\"Refunded\": false}")}
                WHERE jsonb_array_length(p."Actions") > 0;
                """);
        }

        // Merges an object into every element of a JSON array column, keeping order.
        private static string Each(string column, string add) =>
            $"(SELECT jsonb_agg(x || '{add}'::jsonb ORDER BY i) FROM jsonb_array_elements(p.{column}) WITH ORDINALITY e(x, i))";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "GameParticipants" p SET "Units" = (
                    SELECT jsonb_agg(x - 'Statuses' ORDER BY i) FROM jsonb_array_elements(p."Units") WITH ORDINALITY e(x, i))
                WHERE jsonb_array_length(p."Units") > 0;
                UPDATE "GameParticipants" p SET "Actions" = (
                    SELECT jsonb_agg(x - 'Refunded' ORDER BY i) FROM jsonb_array_elements(p."Actions") WITH ORDINALITY e(x, i))
                WHERE jsonb_array_length(p."Actions") > 0;
                """);

            migrationBuilder.DropColumn(
                name: "Bonuses",
                table: "GameParticipants");
        }
    }
}
