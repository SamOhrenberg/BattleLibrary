using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrimaryLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Mission",
                table: "GameParticipants",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            // Existing rounds have no primary lines.
            migrationBuilder.Sql("""
                UPDATE "GameParticipants" p SET "Rounds" = (
                    SELECT jsonb_agg(x || '{"Primaries": []}'::jsonb ORDER BY i)
                    FROM jsonb_array_elements(p."Rounds") WITH ORDINALITY e(x, i))
                WHERE jsonb_array_length(p."Rounds") > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // PrimaryScore already holds each round's total.
            migrationBuilder.Sql("""
                UPDATE "GameParticipants" p SET "Rounds" = (
                    SELECT jsonb_agg(x - 'Primaries' ORDER BY i)
                    FROM jsonb_array_elements(p."Rounds") WITH ORDINALITY e(x, i))
                WHERE jsonb_array_length(p."Rounds") > 0;
                """);

            migrationBuilder.DropColumn(
                name: "Mission",
                table: "GameParticipants");
        }
    }
}
