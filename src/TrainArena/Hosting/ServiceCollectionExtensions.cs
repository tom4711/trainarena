using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Game;
using TrainArena.Hubs;
using TrainArena.Images;

namespace TrainArena.Hosting;

internal static class ServiceCollectionExtensions
{
    /// <summary>Registers Razor Pages, SignalR, game services (coordinator, store, scheduler), image store and the SQLite database.</summary>
    public static IServiceCollection AddTrainArena(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        string dataRoot)
    {
        var settings = configuration.GetSection(TrainArenaOptions.SectionName);
        services.AddOptions<TrainArenaOptions>().Bind(settings)
            .PostConfigure(options => options.Database =
                string.IsNullOrWhiteSpace(options.Database) ? Path.Combine(dataRoot, "trainarena.db") : options.Database)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RoomRetentionOptions>().Bind(settings).ValidateDataAnnotations().ValidateOnStart();

        services.AddRazorPages(options => options.Conventions.AuthorizeFolder("/", AdminPolicy.Name));
        services.AddSignalR(options =>
        {
            if (environment.IsDevelopment())
            {
                options.EnableDetailedErrors = true;
            }
        });
        services.AddSingleton<RoomCodeGenerator>();
        services.AddSingleton<GameSessionStore>();
        services.AddSingleton<RoomScheduler>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AdminAccess>();
        services.AddAdminPolicy();
        services.AddSingleton<IQuizQuestionSource, EfQuizQuestionSource>();
        services.AddSingleton<IGameConnections, SignalRGameConnections>();
        services.AddSingleton<RoomNotifier>();
        services.AddSingleton<GameFinisher>();
        services.AddSingleton<RoundFlow>();
        services.AddSingleton<RaceFlow>();
        services.AddSingleton<ReconnectSync>();
        services.AddSingleton<RoomConnections>();
        services.AddSingleton<GameCoordinator>();
        services.AddSingleton<AbandonedRoomSweeper>();
        services.AddHostedService<AbandonedRoomCleanupService>();
        services.AddSingleton(sp =>
            new QuestionImageStore(sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
        services.AddScoped<QuizEditorService>();

        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseSqlite($"Data Source={sp.GetRequiredService<IOptions<TrainArenaOptions>>().Value.Database}"));
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

        // Containers lose their file system when they are recreated. Without the keys, editor forms
        // that are still open in a browser are rejected (antiforgery).
        services.AddOptions<KeyManagementOptions>()
            .Configure<IOptions<TrainArenaOptions>, ILoggerFactory>((keys, options, loggers) =>
            {
                if (options.Value.KeyDirectory is { Length: > 0 } directory)
                {
                    keys.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(directory), loggers);
                }
            });

        return services;
    }
}
