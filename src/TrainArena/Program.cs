using Microsoft.Extensions.Options;
using TrainArena;
using TrainArena.Data;
using TrainArena.Hosting;
using TrainArena.Hubs;

// Composition root. Packaging details live in Hosting/ (MacAppBundle, ListenUrls, DesktopShell, StartupLog),
// DI in ServiceCollectionExtensions.AddTrainArena, minimal APIs in TrainArenaApi.MapTrainArenaApi.
const string HubPath = "/hubs/game";
var hasBundle = MacAppBundle.TryGetResources(out var bundleResources);
var dataRoot = MacAppBundle.ResolveDataRoot(hasBundle ? bundleResources : null);
StartupLog.Write(dataRoot, $"Starting TrainArena {AppVersion.Display}; dataRoot={dataRoot}");

// macOS .app: one instance only — a second double-click reopens the browser.
using var instanceMutex = new Mutex(true, "Local\\TrainArena.SingleInstance", out var createdNew);
if (hasBundle && !createdNew)
{
    var existing = ListenUrls.ReadFile(dataRoot);
    StartupLog.Write(dataRoot, $"Another instance is running; opening {existing}");
    DesktopShell.OpenInBrowser(existing);
    DesktopShell.NotifyMac("TrainArena", $"Läuft bereits — Browser öffnet {existing}");
    return;
}

try
{
    // Before the builder: it serves files only from a wwwroot that already exists.
    Directory.CreateDirectory(Path.Combine(dataRoot, "wwwroot", "uploads"));

    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = dataRoot,
    });
    builder.Configuration.AddTrainArenaEnvironment();
    builder.Services.AddTrainArena(builder.Configuration, builder.Environment, dataRoot);

    var listenUrl = ListenUrls.Pick(EnvironmentSettings.ListenUrls(builder.Configuration));
    builder.WebHost.UseUrls(listenUrl);
    var browserUrl = ListenUrls.ToBrowserUrl(listenUrl);
    ListenUrls.WriteFile(dataRoot, browserUrl);
    StartupLog.Write(dataRoot, $"Listen URL: {listenUrl}; browser: {browserUrl}");

    var app = builder.Build();
    if (await StartupCheck.FindInvalidSettingsAsync(app.Services) is { } invalid)
    {
        StartupLog.Write(dataRoot, invalid);
        Console.Error.WriteLine(invalid);
        if (hasBundle)
            DesktopShell.NotifyMac("TrainArena", invalid);
        Environment.ExitCode = 1;
        return;
    }

    var database = app.Services.GetRequiredService<IOptions<TrainArenaOptions>>().Value.Database!;
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(database))!);
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedData.EnsureSeededAsync(db);
    }

    app.UseCrossOriginGuard(HubPath);
    app.UseDefaultFiles();
    app.UseStaticFiles(StaticFileHeaders.Options);
    app.UseAuthorization();
    app.MapRazorPages();
    app.MapHub<GameHub>(HubPath).AllowAnonymous(); // players; CreateRoom checks AdminAccess itself
    app.MapTrainArenaApi(browserUrl, dataRoot);

    // Open Safari/Chrome only for packaged .app (Finder has no console).
    if (hasBundle)
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            StartupLog.Write(dataRoot, $"ApplicationStarted — opening {browserUrl}");
            DesktopShell.OpenInBrowser(browserUrl);
            DesktopShell.NotifyMac("TrainArena", $"Bereit: {browserUrl}");
        });
    }

    var adminAccess = app.Services.GetRequiredService<AdminAccess>();
    StartupLog.Write(dataRoot, adminAccess.OpenToEveryone
        ? "WARNING: Container without TRAINARENA_ADMIN_PIN — host UI and editor are open to the whole network."
        : adminAccess.PinConfigured
            ? "Admin: host machine or PIN sign-in"
            : "Admin: host machine only (set TRAINARENA_ADMIN_PIN for other devices)");
    StartupLog.Write(dataRoot, "Host starting");
    await app.RunAsync();
}
catch (Exception ex)
{
    StartupLog.Write(dataRoot, $"FATAL: {ex}");
    Console.Error.WriteLine(ex);
    if (hasBundle)
        DesktopShell.NotifyMac("TrainArena", "Start fehlgeschlagen — siehe startup.log");
    Environment.ExitCode = 1;
    throw;
}

public partial class Program;
