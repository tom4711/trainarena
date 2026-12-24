using Microsoft.EntityFrameworkCore;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Game;

namespace TrainArena.Hosting;

internal static class ServiceCollectionExtensions
{
    /// <summary>Registers Razor Pages, SignalR, game services (coordinator, store, scheduler), image store and the SQLite database.</summary>
    public static IServiceCollection AddTrainArena(
        this IServiceCollection services,
        IHostEnvironment environment,
        string dataRoot)
    {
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
        services.AddSingleton<GameCoordinator>();
        services.AddSingleton<AbandonedRoomSweeper>();
        services.AddHostedService<AbandonedRoomCleanupService>();
        services.AddSingleton(sp =>
            new QuestionImageStore(sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
        services.AddScoped<QuizEditorService>();

        var dbPath = Environment.GetEnvironmentVariable("TRAINARENA_DB")
            ?? Path.Combine(dataRoot, "trainarena.db");
        var dbDir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dbDir))
            Directory.CreateDirectory(dbDir);

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={dbPath}"));

        return services;
    }
}
