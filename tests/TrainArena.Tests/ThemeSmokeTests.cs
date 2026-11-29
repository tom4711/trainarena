using System.Net;

namespace TrainArena.Tests;

public class ThemeSmokeTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly HttpClient _client;

    public ThemeSmokeTests(TrainArenaWebAppFactory factory) => _client = factory.CreateClient();

    [Theory]
    [InlineData("/")]
    [InlineData("/Editor")]
    [InlineData("/player/")]
    public async Task Page_LoadsThemeAndHasToggle(string url)
    {
        var res = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var html = await res.Content.ReadAsStringAsync();
        Assert.Contains("/js/theme.js", html, StringComparison.Ordinal);
        Assert.Contains("/css/theme.css", html, StringComparison.Ordinal);
        Assert.Contains("data-theme-toggle", html, StringComparison.Ordinal);

        // theme.js must run before the stylesheets so the stored choice applies before first paint.
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];
        Assert.True(
            head.IndexOf("/js/theme.js", StringComparison.Ordinal) < head.IndexOf("/css/theme.css", StringComparison.Ordinal),
            "theme.js should load before theme.css");
    }

    [Fact]
    public async Task ThemeCss_DefinesLightAndDarkTokens()
    {
        var css = await _client.GetStringAsync("/css/theme.css");
        Assert.Contains("prefers-color-scheme: light", css, StringComparison.Ordinal);
        Assert.Contains(":root[data-theme=\"light\"]", css, StringComparison.Ordinal);
        Assert.Contains(":root:not([data-theme=\"dark\"])", css, StringComparison.Ordinal);
        Assert.Contains("--ans-1", css, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/fonts/inter-latin-wght-normal.woff2")]
    [InlineData("/fonts/space-grotesk-latin-wght-normal.woff2")]
    public async Task BundledFonts_AreServedLocally(string url)
    {
        var res = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }
}
