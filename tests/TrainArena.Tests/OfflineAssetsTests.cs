using System.Net;
using System.Text.RegularExpressions;

namespace TrainArena.Tests;

/// <summary>The app runs in a LAN without internet, so pages must not load anything from other hosts (#94).</summary>
public class OfflineAssetsTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly HttpClient _client;

    public OfflineAssetsTests(TrainArenaWebAppFactory factory) => _client = factory.CreateClient();

    [Theory]
    [InlineData("/")]
    [InlineData("/player/index.html")]
    [InlineData("/Editor")]
    [InlineData("/Editor/Edit/11111111-1111-1111-1111-111111111111")]
    [InlineData("/admin/login")]
    public async Task Page_LoadsOnlyLocalResources(string page)
    {
        var html = await _client.GetStringAsync(page);
        var resources = Regex.Matches(html, """<(?:script|link|img|audio|source|iframe)\b[^>]*?\s(?:src|href)="([^"]+)" """.TrimEnd())
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(resources);
        Assert.DoesNotContain(resources, r => r.StartsWith("//", StringComparison.Ordinal) || r.Contains("://", StringComparison.Ordinal));
        foreach (var script in resources.Where(r => r.StartsWith('/') && r.EndsWith(".js", StringComparison.Ordinal)))
        {
            Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(script)).StatusCode);
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/player/index.html")]
    public async Task LivePages_UseTheBundledSignalRClient(string page) =>
        Assert.Contains("src=\"/lib/signalr/signalr.min.js\"", await _client.GetStringAsync(page), StringComparison.Ordinal);
}
