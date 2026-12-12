using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainArena.Data.Migrations;

/// <inheritdoc />
public partial class AddMultiSelect : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CorrectIndexes",
            table: "Questions",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CorrectIndexes",
            table: "Questions");
    }
}
