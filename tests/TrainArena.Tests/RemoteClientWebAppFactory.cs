using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace TrainArena.Tests;

/// <summary>Every request looks like it comes from another device in the LAN.</summary>
public sealed class RemoteClientWebAppFactory : TrainArenaWebAppFactory
{
    private readonly string? _pin;

    public RemoteClientWebAppFactory(string? pin = null) => _pin = pin;

    public static readonly IPAddress RemoteAddress = IPAddress.Parse("203.0.113.7");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (_pin is not null)
        {
            builder.UseSetting("TrainArena:AdminPin", _pin);
        }

        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, RemoteAddressFilter>());
    }

    private sealed class RemoteAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = RemoteAddress;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
