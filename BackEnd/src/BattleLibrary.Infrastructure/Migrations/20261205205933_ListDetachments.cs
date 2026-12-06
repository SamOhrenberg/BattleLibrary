using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ListDetachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detachments",
                table: "ArmyLists",
                type: "jsonb",
                nullable: true);

            // Each list's old detachment becomes its first detachment.
            migrationBuilder.Sql("""
                UPDATE "ArmyLists" SET "Detachments" = CASE
                    WHEN btrim(coalesce("Detachment", '')) = '' THEN '[]'::jsonb
                    ELSE jsonb_build_array(jsonb_build_object('Name', "Detachment", 'Points', NULL, 'Rules', NULL))
                END;
                """);

            migrationBuilder.DropColumn(
                name: "Detachment",
                table: "ArmyLists");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detachment",
                table: "ArmyLists",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "ArmyLists" SET "Detachment" = nullif(left("Detachments" -> 0 ->> 'Name', 200), '');
                """);

            migrationBuilder.DropColumn(
                name: "Detachments",
                table: "ArmyLists");
        }
    }
}
