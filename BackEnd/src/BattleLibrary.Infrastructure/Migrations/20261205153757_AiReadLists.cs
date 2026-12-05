using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AiReadLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AiRead",
                table: "ArmyLists",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Every AI edit showed the list, so those lists were read too.
            migrationBuilder.Sql("UPDATE \"ArmyLists\" SET \"AiRead\" = TRUE WHERE \"AiEdited\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiRead",
                table: "ArmyLists");
        }
    }
}
