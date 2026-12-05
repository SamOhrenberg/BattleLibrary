using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BattleSizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BattleSizes",
                table: "GameSystems",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UsesPoints",
                table: "GameSystems",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // The sizes that were built into live games; Kill Team is played without points.
            migrationBuilder.Sql("""
                UPDATE "GameSystems"
                SET "BattleSizes" = '[{"Name":"Incursion","Points":1000},{"Name":"Strike Force","Points":2000},{"Name":"Onslaught","Points":3000}]'
                WHERE "Key" = 'wh40k';
                UPDATE "GameSystems" SET "BattleSizes" = '[]' WHERE "BattleSizes" IS NULL;
                UPDATE "GameSystems" SET "UsesPoints" = false WHERE "Key" = 'kill-team';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BattleSizes",
                table: "GameSystems");

            migrationBuilder.DropColumn(
                name: "UsesPoints",
                table: "GameSystems");
        }
    }
}
