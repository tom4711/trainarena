using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace TrainArena.Tests;

/// <summary>
/// Test server whose game clock (coordinator and room timers) is a <see cref="FakeTimeProvider"/>,
/// so timer tests advance time instead of waiting for it (#67).
/// </summary>
public sealed class FakeClockWebAppFactory : TrainArenaWebAppFactory
{
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}
