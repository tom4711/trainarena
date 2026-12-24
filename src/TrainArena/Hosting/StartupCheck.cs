using Microsoft.Extensions.Options;

namespace TrainArena.Hosting;

/// <summary>Checks the settings before the database is touched, so a typo gives one clear line instead of a stack trace.</summary>
internal static class StartupCheck
{
    /// <summary>Message about invalid settings, or null when all are fine.</summary>
    public static async Task<string?> FindInvalidSettingsAsync(IServiceProvider services)
    {
        try
        {
            await services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync();
            return null;
        }
        catch (Exception ex) when (Describe(ex) is { Length: > 0 } details)
        {
            return $"Ungültige Einstellung: {details}";
        }
    }

    private static string Describe(Exception exception) => exception switch
    {
        AggregateException several => string.Join(" ", several.InnerExceptions.Select(Describe)),
        OptionsValidationException invalid => string.Join(" ", invalid.Failures),
        // A value that cannot be converted, e.g. text where a number is expected.
        InvalidOperationException notConvertible => notConvertible.Message,
        _ => "",
    };
}
