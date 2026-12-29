using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainArena.Data.Migrations;

/// <inheritdoc />
public partial class AddEstimateQuestions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>(
            name: "EstimateTarget",
            table: "Questions",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "EstimateTolerance",
            table: "Questions",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EstimateUnit",
            table: "Questions",
            type: "TEXT",
            maxLength: 40,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EstimateTarget",
            table: "Questions");

        migrationBuilder.DropColumn(
            name: "EstimateTolerance",
            table: "Questions");

        migrationBuilder.DropColumn(
            name: "EstimateUnit",
            table: "Questions");
    }
}
