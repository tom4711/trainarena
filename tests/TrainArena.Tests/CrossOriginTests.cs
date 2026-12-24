using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using TrainArena.Hosting;

namespace TrainArena.Tests;

/// <summary>Another website open on the host machine must not control the server (#98).</summary>
public class CrossOriginTests
{
    [Theory]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "null")]
    [InlineData("Origin", "http://localhost:9999")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    public async Task Shutdown_FromOtherSite_IsForbidden(string header, string value)
    {
        await using var factory = new TrainArenaWebAppFactory();
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(factory, HttpMethod.Post, "/api/shutdown", header, value));
    }

    [Theory]
    [InlineData("Origin", "http://localhost")]
    [InlineData("Sec-Fetch-Site", "same-origin")]
    public async Task Shutdown_FromHostPage_Works(string header, string value)
    {
        await using var factory = new TrainArenaWebAppFactory();
        Assert.Equal(HttpStatusCode.OK, await SendAsync(factory, HttpMethod.Post, "/api/shutdown", header, value));
    }

    [Fact]
    public async Task Hub_RejectsOtherSites()
    {
        await using var factory = new TrainArenaWebAppFactory();
        const string negotiate = "/hubs/game/negotiate?negotiateVersion=1";
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(factory, HttpMethod.Post, negotiate, "Origin", "https://evil.example"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(factory, HttpMethod.Post, negotiate, "Origin", "http://localhost"));
        // WebSockets start with a GET and are not covered by the browser's own cross-origin rules.
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(factory, HttpMethod.Get, "/hubs/game", "Origin", "https://evil.example"));
    }

    [Theory]
    [InlineData("http://192.168.1.20:5175", "192.168.1.20:5175", true)]
    [InlineData("http://192.168.1.20:5175", "192.168.1.20:5176", false)]
    [InlineData("https://quiz.example", "quiz.example", true)]
    [InlineData("http://[::1]:5175", "[::1]:5175", true)]
    public void IsSameOrigin_ComparesHostAndPort(string origin, string host, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        context.Request.Headers.Origin = origin;
        Assert.Equal(expected, CrossOriginGuard.IsSameOrigin(context.Request));
    }

    [Fact]
    public async Task ForeignHostName_DoesNotCountAsHostMachine()
    {
        // DNS rebinding: origin and host match, but the name is not one of this machine.
        await using var factory = new TrainArenaWebAppFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Host = "evil.example";
        client.DefaultRequestHeaders.Add("Origin", "http://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/shutdown", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/player/")).StatusCode);
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("[::1]", true)]
    [InlineData("localhost.evil.example", false)]
    [InlineData("", false)]
    public void IsOwnHostName_AcceptsAddressesAndLocalNames(string host, bool expected) =>
        Assert.Equal(expected, AdminAccess.IsOwnHostName(host));

    [Fact]
    public void IsOwnHostName_AcceptsMachineName()
    {
        Assert.True(AdminAccess.IsOwnHostName(Environment.MachineName));
        Assert.True(AdminAccess.IsOwnHostName(Environment.MachineName + ".local"));
    }

    private static async Task<HttpStatusCode> SendAsync(
        TrainArenaWebAppFactory factory, HttpMethod method, string path, string header, string value)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(header, value);
        return (await factory.CreateClient().SendAsync(request)).StatusCode;
    }
}
