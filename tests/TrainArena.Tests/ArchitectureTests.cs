using NetArchTest.Rules;

namespace TrainArena.Tests;

/// <summary>Which part of the app may know which other part (#110). See <c>docs/architecture.md</c>.</summary>
public class ArchitectureTests
{
    private static readonly string[] Layers =
        ["Application", "Contracts", "Data", "Game", "Hosting", "Hubs", "Images", "Import", "Pages"];

    [Theory]
    [InlineData("Contracts")]
    [InlineData("Game")]
    [InlineData("Data")]
    [InlineData("Images")]
    [InlineData("Import", "Data", "Images")]
    [InlineData("Application", "Contracts", "Game", "Data", "Import", "Images")]
    public void Layer_KnowsOnly(string layer, params string[] allowed)
    {
        var forbidden = Layers.Except([layer, .. allowed]).Select(l => $"TrainArena.{l}").ToArray();
        var types = Types.InAssembly(typeof(Program).Assembly).That().ResideInNamespace($"TrainArena.{layer}");
        Assert.NotEmpty(types.GetTypes());

        var result = types.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        Assert.True(result.IsSuccessful, $"{layer}: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void TheCheckSeesDependencies()
    {
        var result = Types.InAssembly(typeof(Program).Assembly)
            .That().ResideInNamespace("TrainArena.Hubs")
            .ShouldNot().HaveDependencyOnAny("TrainArena.Application")
            .GetResult();

        Assert.False(result.IsSuccessful);
    }
}
