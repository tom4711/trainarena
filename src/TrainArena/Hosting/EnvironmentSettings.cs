using Microsoft.Extensions.Configuration.Memory;

namespace TrainArena.Hosting;

/// <summary>Reads environment variables at startup. The rest of the app only sees <see cref="TrainArenaOptions"/>.</summary>
internal static class EnvironmentSettings
{
    private const string DefaultUrls = "http://0.0.0.0:5175";

    private static readonly (string Variable, string Option)[] Mapping =
    [
        ("TRAINARENA_ADMIN_PIN", nameof(TrainArenaOptions.AdminPin)),
        ("TRAINARENA_DB", nameof(TrainArenaOptions.Database)),
        ("TRAINARENA_KEYS", nameof(TrainArenaOptions.KeyDirectory)),
        // Set by the .NET base images: in a container every device looks remote, so nobody could sign in.
        ("DOTNET_RUNNING_IN_CONTAINER", nameof(TrainArenaOptions.AdminOpenWithoutPin)),
    ];

    /// <summary>Maps the short variables to options. They come first, so every other source overrides them.</summary>
    public static void AddTrainArenaEnvironment(this IConfigurationManager configuration)
    {
        var values = Mapping
            .Select(m => KeyValuePair.Create(
                $"{TrainArenaOptions.SectionName}:{m.Option}",
                Environment.GetEnvironmentVariable(m.Variable)))
            .Where(v => !string.IsNullOrWhiteSpace(v.Value));
        configuration.Sources.Insert(0, new MemoryConfigurationSource { InitialData = values.ToList() });
    }

    /// <summary>
    /// Listen address. <c>appsettings.json</c> contains a default for <c>urls</c> that would win over
    /// <c>ASPNETCORE_URLS</c>, so the variable is read directly.
    /// </summary>
    public static string ListenUrls(IConfiguration configuration) =>
        Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? configuration["urls"] ?? DefaultUrls;
}
