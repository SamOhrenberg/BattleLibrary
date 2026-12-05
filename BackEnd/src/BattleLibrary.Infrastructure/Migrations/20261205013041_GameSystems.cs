using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GameSystems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxRounds",
                table: "GameSessions",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<bool>(
                name: "PerPlayerTurns",
                table: "GameSessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<string>>(
                name: "Phases",
                table: "GameSessions",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "GameSystems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    UnitStats = table.Column<List<string>>(type: "text[]", nullable: false),
                    Phases = table.Column<List<string>>(type: "text[]", nullable: false),
                    PerPlayerTurns = table.Column<bool>(type: "boolean", nullable: false),
                    Rounds = table.Column<int>(type: "integer", nullable: false),
                    UnitLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    UnitsLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    EnhancementLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    EnhancementsLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    DetachmentLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    WeaponTypes = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameSystems", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GameSystems_Key",
                table: "GameSystems",
                column: "Key",
                unique: true);

            // The built-in systems, as editable rows.
            migrationBuilder.Sql("""
                INSERT INTO "GameSystems" ("Id", "Key", "Name", "SortOrder", "UnitStats", "WeaponTypes", "Phases", "PerPlayerTurns", "Rounds",
                    "UnitLabel", "UnitsLabel", "EnhancementLabel", "EnhancementsLabel", "DetachmentLabel", "CreatedAt", "UpdatedAt")
                VALUES
                ('0193a000-0000-7000-8000-000000000001', 'wh40k', 'Warhammer 40,000', 0,
                    ARRAY['M','T','SV','W','LD','OC'],
                    '[{"Name":"Ranged","Columns":["Range","A","BS","S","AP","D"]},{"Name":"Melee","Columns":["Range","A","WS","S","AP","D"]}]',
                    ARRAY['Command','Movement','Shooting','Charge','Fight'], true, 5,
                    'Unit', 'Units', 'Enhancement', 'Enhancements', 'Detachment', now(), now()),
                ('0193a000-0000-7000-8000-000000000002', 'kill-team', 'Kill Team', 1,
                    ARRAY['APL','Move','Save','Wounds'],
                    '[{"Name":"Ranged","Columns":["A","Hit","Dmg"]},{"Name":"Melee","Columns":["A","Hit","Dmg"]}]',
                    ARRAY['Strategy','Firefight'], false, 4,
                    'Operative', 'Operatives', 'Equipment', 'Equipment', 'Kill team', now(), now()),
                ('0193a000-0000-7000-8000-000000000003', 'other', 'Other', 100,
                    ARRAY[]::text[],
                    '[{"Name":"Ranged","Columns":["Range","A","Hit","Dmg"]},{"Name":"Melee","Columns":["Range","A","Hit","Dmg"]}]',
                    ARRAY[]::text[], false, 5,
                    'Unit', 'Units', 'Enhancement', 'Enhancements', 'Detachment', now(), now());
                """);

            // Existing sessions take the round structure of their system.
            migrationBuilder.Sql("""
                UPDATE "GameSessions" s
                SET "Phases" = g."Phases", "PerPlayerTurns" = g."PerPlayerTurns", "MaxRounds" = g."Rounds"
                FROM "GameSystems" g
                WHERE g."Key" = s."GameSystemKey";
                """);

            // Weapons stored a melee flag; they now name a weapon type.
            migrationBuilder.Sql("""
                UPDATE "ListEntries" SET "Datasheet" = jsonb_set("Datasheet", '{Weapons}', (
                    SELECT coalesce(jsonb_agg((w - 'Melee') || jsonb_build_object('Type', CASE WHEN (w->>'Melee')::boolean THEN 'Melee' ELSE 'Ranged' END)), '[]'::jsonb)
                    FROM jsonb_array_elements("Datasheet"->'Weapons') w))
                WHERE "Datasheet" ? 'Weapons';
                UPDATE "LoadoutPresets" SET "Datasheet" = jsonb_set("Datasheet", '{Weapons}', (
                    SELECT coalesce(jsonb_agg((w - 'Melee') || jsonb_build_object('Type', CASE WHEN (w->>'Melee')::boolean THEN 'Melee' ELSE 'Ranged' END)), '[]'::jsonb)
                    FROM jsonb_array_elements("Datasheet"->'Weapons') w))
                WHERE "Datasheet" ? 'Weapons';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "ListEntries" SET "Datasheet" = jsonb_set("Datasheet", '{Weapons}', (
                    SELECT coalesce(jsonb_agg((w - 'Type') || jsonb_build_object('Melee', lower(w->>'Type') = 'melee')), '[]'::jsonb)
                    FROM jsonb_array_elements("Datasheet"->'Weapons') w))
                WHERE "Datasheet" ? 'Weapons';
                UPDATE "LoadoutPresets" SET "Datasheet" = jsonb_set("Datasheet", '{Weapons}', (
                    SELECT coalesce(jsonb_agg((w - 'Type') || jsonb_build_object('Melee', lower(w->>'Type') = 'melee')), '[]'::jsonb)
                    FROM jsonb_array_elements("Datasheet"->'Weapons') w))
                WHERE "Datasheet" ? 'Weapons';
                """);

            migrationBuilder.DropTable(
                name: "GameSystems");

            migrationBuilder.DropColumn(
                name: "MaxRounds",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PerPlayerTurns",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "Phases",
                table: "GameSessions");
        }
    }
}
