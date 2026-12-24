using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using TrainArena.Application;
using TrainArena.Hosting;

namespace TrainArena.Tests;

/// <summary>Settings are checked at startup (#112).</summary>
public class SettingsTests
{
    [Fact]
    public async Task Defaults_AreValid()
    {
        await using var services = Build([]);

        Assert.Null(await StartupCheck.FindInvalidSettingsAsync(services));
        Assert.Equal(TimeSpan.FromMinutes(30), services.GetRequiredService<IOptions<RoomRetentionOptions>>().Value.Retention);
        Assert.Equal(Path.Combine("data", "trainarena.db"), services.GetRequiredService<IOptions<TrainArenaOptions>>().Value.Database);
    }

    [Theory]
    [InlineData("AdminPin", "1", "TRAINARENA_ADMIN_PIN")]
    [InlineData("AdminPin", " 12 ", "TRAINARENA_ADMIN_PIN")]
    [InlineData("RoomRetentionMinutes", "0", "zwischen 1 und 1440")]
    [InlineData("RoomRetentionMinutes", "viele", "RoomRetentionMinutes")]
    [InlineData("AdminOpenWithoutPin", "vielleicht", "AdminOpenWithoutPin")]
    public async Task InvalidValue_IsNamed(string key, string value, string expected)
    {
        await using var services = Build([(key, value)]);

        var message = await StartupCheck.FindInvalidSettingsAsync(services);

        Assert.StartsWith("Ungültige Einstellung: ", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1234")]
    [InlineData(" 482913 ")]
    public async Task AdminPin_EmptyOrLongEnough_IsValid(string pin)
    {
        await using var services = Build([("AdminPin", pin)]);
        Assert.Null(await StartupCheck.FindInvalidSettingsAsync(services));
    }

    private static ServiceProvider Build((string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => KeyValuePair.Create($"TrainArena:{s.Key}", (string?)s.Value)))
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddTrainArena(configuration, new HostingEnvironment { EnvironmentName = "Production" }, "data")
            .BuildServiceProvider();
    }
}
