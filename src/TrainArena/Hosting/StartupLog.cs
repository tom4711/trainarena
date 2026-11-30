namespace TrainArena.Hosting;

/// <summary>Appends to <c>startup.log</c> in the data root (Finder-started .app has no console).</summary>
internal static class StartupLog
{
    public static void Write(string dataRoot, string message)
    {
        try
        {
            var path = Path.Combine(dataRoot, "startup.log");
            File.AppendAllText(path, $"{DateTimeOffset.Now:o} {message}{Environment.NewLine}");
        }
        catch
        {
            // ignore logging failures
        }
    }
}
