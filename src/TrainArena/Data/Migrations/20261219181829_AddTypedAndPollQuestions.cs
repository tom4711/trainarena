using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainArena.Data.Migrations;

/// <inheritdoc />
public partial class AddTypedAndPollQuestions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IgnoreCase",
            table: "Questions",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IgnoreCase",
            table: "Questions");
    }
}
