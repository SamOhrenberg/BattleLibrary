using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LiveGameOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FirstParticipantId",
                table: "GameSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TrackPhases",
                table: "GameSessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Games made before this keep the phase tracker they had.
            migrationBuilder.Sql("""UPDATE "GameSessions" SET "TrackPhases" = true;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FirstParticipantId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "TrackPhases",
                table: "GameSessions");
        }
    }
}
