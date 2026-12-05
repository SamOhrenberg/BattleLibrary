using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleLibrary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Datasheets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "ListEntries", "LoadoutPresets" })
            {
                migrationBuilder.AddColumn<string>(name: "Datasheet", table: table, type: "jsonb", nullable: true);
                migrationBuilder.AddColumn<string>(name: "Enhancements", table: table, type: "jsonb", nullable: true);

                // The single enhancement becomes the first entry of the list.
                migrationBuilder.Sql($"""
                    UPDATE "{table}" SET "Enhancements" = CASE
                        WHEN "Enhancement" IS NULL OR btrim("Enhancement") = '' THEN '[]'::jsonb
                        ELSE jsonb_build_array(jsonb_build_object('Name', "Enhancement", 'Points', NULL))
                    END;
                    """);

                migrationBuilder.DropColumn(name: "Enhancement", table: table);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "ListEntries", "LoadoutPresets" })
            {
                migrationBuilder.AddColumn<string>(
                    name: "Enhancement", table: table, type: "character varying(200)", maxLength: 200, nullable: true);

                // Keeps the first enhancement's name; the rest are lost.
                migrationBuilder.Sql($"""
                    UPDATE "{table}" SET "Enhancement" = left("Enhancements" -> 0 ->> 'Name', 200);
                    """);

                migrationBuilder.DropColumn(name: "Datasheet", table: table);
                migrationBuilder.DropColumn(name: "Enhancements", table: table);
            }
        }
    }
}
