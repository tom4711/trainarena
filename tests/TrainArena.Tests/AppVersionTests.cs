using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Data;

namespace TrainArena.Tests;

public class AppVersionTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly HttpClient _client;

    public AppVersionTests(TrainArenaWebAppFactory factory) => _client = factory.CreateClient();

    [Fact]
    public void Display_IsNonEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppVersion.Display));
    }

    [Fact]
    public async Task Health_IncludesVersion()
    {
        var res = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ok", json.GetProperty("status").GetString());
        var version = json.GetProperty("version").GetString();
        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.Equal(AppVersion.Display, version);
    }

    [Fact]
    public async Task Health_Reports503_WhenTheDatabaseIsGone()
    {
        await using var factory = new TrainArenaWebAppFactory();
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var connection = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetDbConnection();
            SqliteConnection.ClearAllPools();
            File.Delete(connection.DataSource);
        }

        var res = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Equal("unhealthy", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task HostPage_ShowsAppVersion()
    {
        var html = await _client.GetStringAsync("/");
        Assert.Contains("app-version", html, StringComparison.Ordinal);
        Assert.Contains($"v{AppVersion.Display}", html, StringComparison.Ordinal);
    }
}
