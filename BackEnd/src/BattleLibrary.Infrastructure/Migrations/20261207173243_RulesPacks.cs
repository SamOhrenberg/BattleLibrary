using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RulesPacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RulesPackId",
                table: "ArmyLists",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RulesPacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameSystemKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Legend = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    LookupKeywords = table.Column<List<string>>(type: "text[]", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Checklist = table.Column<string>(type: "jsonb", nullable: true),
                    Rules = table.Column<string>(type: "jsonb", nullable: true),
                    Stratagems = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RulesPacks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RulesPacks_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArmyLists_RulesPackId",
                table: "ArmyLists",
                column: "RulesPackId");

            migrationBuilder.CreateIndex(
                name: "IX_RulesPacks_UserId_GameSystemKey",
                table: "RulesPacks",
                columns: new[] { "UserId", "GameSystemKey" });

            migrationBuilder.AddForeignKey(
                name: "FK_ArmyLists_RulesPacks_RulesPackId",
                table: "ArmyLists",
                column: "RulesPackId",
                principalTable: "RulesPacks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ArmyLists_RulesPacks_RulesPackId",
                table: "ArmyLists");

            migrationBuilder.DropTable(
                name: "RulesPacks");

            migrationBuilder.DropIndex(
                name: "IX_ArmyLists_RulesPackId",
                table: "ArmyLists");

            migrationBuilder.DropColumn(
                name: "RulesPackId",
                table: "ArmyLists");
        }
    }
}
