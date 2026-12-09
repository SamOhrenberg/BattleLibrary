using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RulesPackSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Guid>>(
                name: "RulesPackIds",
                table: "ArmyLists",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            // A list's one pack becomes the first of its packs.
            migrationBuilder.Sql("""
                UPDATE "ArmyLists" SET "RulesPackIds" = ARRAY["RulesPackId"] WHERE "RulesPackId" IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_ArmyLists_RulesPacks_RulesPackId",
                table: "ArmyLists");

            migrationBuilder.DropIndex(
                name: "IX_ArmyLists_RulesPackId",
                table: "ArmyLists");

            migrationBuilder.DropColumn(
                name: "RulesPackId",
                table: "ArmyLists");

            migrationBuilder.AddColumn<string>(
                name: "GameMode",
                table: "ArmyLists",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Detachments",
                table: "RulesPacks",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Enhancements",
                table: "RulesPacks",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "RulesPacks",
                type: "jsonb",
                nullable: true);

            migrationBuilder.Sql("""UPDATE "RulesPacks" SET "Detachments" = '[]'::jsonb, "Enhancements" = '[]'::jsonb;""");

            // Existing items print on the sheet in every game mode; a stratagem's one
            // phase becomes its list of phases.
            const string phases =
                "(x - 'Phase') || jsonb_build_object('Phases', CASE WHEN coalesce(x->>'Phase', '') = '' THEN '[]'::jsonb " +
                "ELSE jsonb_build_array(x->>'Phase') END, 'GameModes', '[]'::jsonb)";
            migrationBuilder.Sql($"""
                UPDATE "RulesPacks" p SET "Rules" = {Each("\"Rules\"", "x || '{\"Use\": \"sheet\", \"GameModes\": []}'::jsonb")}
                WHERE jsonb_array_length(p."Rules") > 0;
                UPDATE "RulesPacks" p SET "Checklist" = {Each("\"Checklist\"", "x || '{\"GameModes\": []}'::jsonb")}
                WHERE jsonb_array_length(p."Checklist") > 0;
                UPDATE "RulesPacks" p SET "Stratagems" = {Each("\"Stratagems\"", phases)}
                WHERE jsonb_array_length(p."Stratagems") > 0;
                """);
        }

        // Maps every element of a JSON array column, keeping order.
        private static string Each(string column, string map) =>
            $"(SELECT jsonb_agg({map} ORDER BY i) FROM jsonb_array_elements(p.{column}) WITH ORDINALITY e(x, i))";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            const string phase =
                "(x - 'Phases' - 'Turn' - 'Limit' - 'Restrictions' - 'GameModes' - 'Source') || jsonb_build_object('Phase', x->'Phases'->>0)";
            migrationBuilder.Sql($"""
                UPDATE "RulesPacks" p SET "Rules" = {Each("\"Rules\"", "x - 'Use' - 'Usage' - 'GameModes' - 'Source'")}
                WHERE jsonb_array_length(p."Rules") > 0;
                UPDATE "RulesPacks" p SET "Checklist" = {Each("\"Checklist\"", "x - 'Detachment' - 'GameModes'")}
                WHERE jsonb_array_length(p."Checklist") > 0;
                UPDATE "RulesPacks" p SET "Stratagems" = {Each("\"Stratagems\"", phase)}
                WHERE jsonb_array_length(p."Stratagems") > 0;
                """);

            migrationBuilder.DropColumn(
                name: "Detachments",
                table: "RulesPacks");

            migrationBuilder.DropColumn(
                name: "Enhancements",
                table: "RulesPacks");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "RulesPacks");

            migrationBuilder.DropColumn(
                name: "GameMode",
                table: "ArmyLists");

            migrationBuilder.AddColumn<Guid>(
                name: "RulesPackId",
                table: "ArmyLists",
                type: "uuid",
                nullable: true);

            // Only the first pack survives the way back.
            migrationBuilder.Sql("""
                UPDATE "ArmyLists" l SET "RulesPackId" = l."RulesPackIds"[1]
                WHERE cardinality(l."RulesPackIds") > 0
                  AND EXISTS (SELECT 1 FROM "RulesPacks" p WHERE p."Id" = l."RulesPackIds"[1]);
                """);

            migrationBuilder.DropColumn(
                name: "RulesPackIds",
                table: "ArmyLists");

            migrationBuilder.CreateIndex(
                name: "IX_ArmyLists_RulesPackId",
                table: "ArmyLists",
                column: "RulesPackId");

            migrationBuilder.AddForeignKey(
                name: "FK_ArmyLists_RulesPacks_RulesPackId",
                table: "ArmyLists",
                column: "RulesPackId",
                principalTable: "RulesPacks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
