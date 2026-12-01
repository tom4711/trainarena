using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainArena.Data.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Quizzes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Quizzes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Questions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                QuizId = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                Option0 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                Option1 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                Option2 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                Option3 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                Option4 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                Option5 = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                DisplayKind = table.Column<int>(type: "INTEGER", nullable: false),
                CorrectIndex = table.Column<int>(type: "INTEGER", nullable: false),
                TimeLimitSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                ImagePath = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true),
                Explanation = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                Tags = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true),
                Points = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Questions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Questions_Quizzes_QuizId",
                    column: x => x.QuizId,
                    principalTable: "Quizzes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Questions_QuizId_SortOrder",
            table: "Questions",
            columns: new[] { "QuizId", "SortOrder" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Questions");

        migrationBuilder.DropTable(
            name: "Quizzes");
    }
}
