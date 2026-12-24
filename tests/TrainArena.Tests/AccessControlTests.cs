using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>Host role, player slots and the admin area are not open to everyone in the LAN.</summary>
public class AccessControlTests
{
    private static readonly Guid SeedQuizId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    // ── Session tokens ────────────────────────────────────────────────────

    [Fact]
    public void TryRebindHost_WithoutToken_IsRejected()
    {
        var session = new GameSessionStore(new RoomCodeGenerator()).Create("host", SeedQuizId);
        Assert.False(session.TryRebindHost("intruder", null));
        Assert.False(session.TryRebindHost("intruder", "wrong"));
        Assert.True(session.IsHost("host"));
    }

    [Fact]
    public void TryRejoin_ConnectedPlayer_NeedsToken()
    {
        var session = new GameSessionStore(new RoomCodeGenerator()).Create("host", SeedQuizId);
        Assert.True(session.TryJoin("Ada", "ada-1").ok);
        var token = session.RejoinTokenFor("Ada");

        var (stolen, error) = session.TryRejoin("Ada", "intruder", null);
        Assert.False(stolen);
        Assert.Equal(GameError.NicknameTaken, error);

        Assert.True(session.TryRejoin("Ada", "ada-2", token).ok);
        Assert.Equal("ada-2", session.Players[0].ConnectionId);
    }

    [Fact]
    public void TryRejoin_DisconnectedPlayer_WithoutToken_GetsNewToken()
    {
        var session = new GameSessionStore(new RoomCodeGenerator()).Create("host", SeedQuizId);
        Assert.True(session.TryJoin("Ada", "ada-1").ok);
        var oldToken = session.RejoinTokenFor("Ada");
        Assert.True(session.MarkDisconnected("ada-1"));

        Assert.True(session.TryRejoin("Ada", "ada-2", null).ok);
        var newToken = session.RejoinTokenFor("Ada");
        Assert.NotEqual(oldToken, newToken);

        // The old browser cannot push the reclaimed player out again.
        Assert.False(session.TryRejoin("Ada", "ada-1", oldToken).ok);
    }

    // ── Hub ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task RejoinHost_WithRoomCodeOnly_IsRejected()
    {
        await using var factory = new TrainArenaWebAppFactory();
        await using var host = await ConnectAsync(factory);
        var created = WaitFor<RoomCreatedMessage>(host, "RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedQuizId, null, null, null, null);
        var room = await created;
        Assert.False(string.IsNullOrEmpty(room.HostToken));

        await using var intruder = await ConnectAsync(factory);
        var error = WaitFor<JoinErrorMessage>(intruder, "JoinError");
        await intruder.InvokeAsync("RejoinHost", room.Code, null);
        Assert.Equal("Kein Host-Zugriff auf diesen Raum.", (await error).Error);

        await using var host2 = await ConnectAsync(factory);
        var again = WaitFor<RoomCreatedMessage>(host2, "RoomCreated");
        await host2.InvokeAsync("RejoinHost", room.Code, room.HostToken);
        Assert.Equal(room.Code, (await again).Code);
    }

    [Fact]
    public async Task RejoinRoom_ConnectedPlayerWithoutToken_IsRejected()
    {
        await using var factory = new TrainArenaWebAppFactory();
        await using var host = await ConnectAsync(factory);
        var created = WaitFor<RoomCreatedMessage>(host, "RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedQuizId, null, null, null, null);
        var room = await created;

        await using var ada = await ConnectAsync(factory);
        var joined = WaitFor<JoinedMessage>(ada, "Joined");
        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        var token = (await joined).RejoinToken;
        Assert.False(string.IsNullOrEmpty(token));

        await using var intruder = await ConnectAsync(factory);
        var error = WaitFor<JoinErrorMessage>(intruder, "JoinError");
        await intruder.InvokeAsync("RejoinRoom", room.Code, "Ada", null);
        Assert.Equal("Nickname bereits vergeben", (await error).Error);

        await using var ada2 = await ConnectAsync(factory);
        var rejoined = WaitFor<JoinedMessage>(ada2, "Joined");
        await ada2.InvokeAsync("RejoinRoom", room.Code, "Ada", token);
        Assert.Equal(token, (await rejoined).RejoinToken);
    }

    [Fact]
    public async Task CreateRoom_FromOtherDevice_IsRejected()
    {
        await using var factory = new RemoteClientWebAppFactory();
        await using var conn = await ConnectAsync(factory);
        var error = WaitFor<JoinErrorMessage>(conn, "JoinError");
        await conn.InvokeAsync("CreateRoom", SeedQuizId, null, null, null, null);
        Assert.Contains("Host-Rechner", (await error).Error, StringComparison.Ordinal);
    }

    // ── HTTP admin area ───────────────────────────────────────────────────

    [Theory]
    [InlineData("/")]
    [InlineData("/Index/")]
    [InlineData("/index/")]
    [InlineData("/%49ndex")]
    [InlineData("/Editor")]
    [InlineData("/editor/")]
    [InlineData("/%45ditor")]
    [InlineData("/Editor/Edit/11111111-1111-1111-1111-111111111111")]
    public async Task AdminPages_FromOtherDevice_RedirectToLogin(string path)
    {
        await using var factory = new RemoteClientWebAppFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/admin/login?returnUrl=", res.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndpointWithoutAccessRule_IsProtected()
    {
        // ASP.NET Core applies the fallback policy to every endpoint that says nothing about access.
        await using var factory = new TrainArenaWebAppFactory();
        var fallback = await factory.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();
        Assert.NotNull(fallback);

        Assert.False(await IsAllowedFrom(RemoteClientWebAppFactory.RemoteAddress));
        Assert.True(await IsAllowedFrom(IPAddress.Loopback));

        async Task<bool> IsAllowedFrom(IPAddress address)
        {
            var http = new DefaultHttpContext();
            http.Connection.RemoteIpAddress = address;
            http.Request.Host = new HostString("localhost");
            return (await authorization.AuthorizeAsync(http.User, http, fallback)).Succeeded;
        }
    }

    [Fact]
    public async Task OnlyPlayerEndpoints_AreOpen()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var open = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => "/" + e.RoutePattern.RawText!.Trim('/'))
            .Distinct()
            .Order(StringComparer.Ordinal);
        Assert.Equal(["/admin/login", "/health", "/hubs/game", "/hubs/game/negotiate"], open);
    }

    [Fact]
    public async Task UnknownPath_FromOtherDevice_StaysNotFound()
    {
        await using var factory = new RemoteClientWebAppFactory();
        var res = await factory.CreateClient().GetAsync("/uploads/missing.png");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Shutdown_FromOtherDevice_IsForbidden()
    {
        await using var factory = new RemoteClientWebAppFactory();
        var client = factory.CreateClient();
        var res = await client.PostAsync("/api/shutdown", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task PlayerPage_FromOtherDevice_StaysOpen()
    {
        await using var factory = new RemoteClientWebAppFactory();
        var client = factory.CreateClient();
        var res = await client.GetAsync("/player/");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Login_WithoutPin_ExplainsHowToSetOne()
    {
        await using var factory = new RemoteClientWebAppFactory();
        var html = await factory.CreateClient().GetStringAsync("/admin/login");
        Assert.Contains("TRAINARENA_ADMIN_PIN", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"pin\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_WithPin_UnlocksEditor()
    {
        await using var factory = new RemoteClientWebAppFactory(pin: "482913");
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var wrong = await client.PostAsync("/admin/login", Form("pin", "000000", "returnUrl", "/Editor"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var ok = await client.PostAsync("/admin/login", Form("pin", "482913", "returnUrl", "/Editor"));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal("/Editor", ok.Headers.Location!.OriginalString);

        var editor = await client.GetAsync("/Editor");
        Assert.Equal(HttpStatusCode.OK, editor.StatusCode);
    }

    [Fact]
    public async Task Login_LocksOutAfterRepeatedWrongPins()
    {
        await using var factory = new RemoteClientWebAppFactory(pin: "482913");
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await client.PostAsync("/admin/login", Form("pin", "1111", "returnUrl", "/"));
        }

        Assert.Equal((HttpStatusCode)429, last!.StatusCode);
        var correct = await client.PostAsync("/admin/login", Form("pin", "482913", "returnUrl", "/"));
        Assert.Equal((HttpStatusCode)429, correct.StatusCode);
    }

    [Fact]
    public async Task Login_RejectsForeignReturnUrl()
    {
        await using var factory = new RemoteClientWebAppFactory(pin: "482913");
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.PostAsync("/admin/login", Form("pin", "482913", "returnUrl", "//evil.example/"));
        Assert.Equal("/", res.Headers.Location!.OriginalString);
    }

    private static FormUrlEncodedContent Form(params string[] pairs) =>
        new(Enumerable.Range(0, pairs.Length / 2).Select(i => new KeyValuePair<string, string>(pairs[2 * i], pairs[2 * i + 1])));

    private static async Task<HubConnection> ConnectAsync(TrainArenaWebAppFactory factory)
    {
        var server = factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(
                new Uri(server.BaseAddress!, "/hubs/game"),
                options => options.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await connection.StartAsync();
        return connection;
    }

    private static Task<T> WaitFor<T>(HubConnection connection, string methodName)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(methodName, payload =>
        {
            var value = payload.Deserialize<T>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (value is not null)
            {
                tcs.TrySetResult(value);
            }
        });
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }
}
