namespace TrainArena.Hosting;

/// <summary>
/// Published / single-file: content next to the binary (cwd is unreliable).
/// macOS .app: MacOS/ = exe, Resources/ = bundled wwwroot (often read-only / App Translocation).
/// Writable state (DB, uploads, logs) → ~/Library/Application Support/TrainArena.
/// </summary>
internal static class MacAppBundle
{
    public static bool TryGetResources(out string resourcesPath)
    {
        resourcesPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources"));
        return Directory.Exists(Path.Combine(resourcesPath, "wwwroot"));
    }

    public static string ResolveDataRoot(string? bundleResources)
    {
        if (bundleResources is null)
            return AppContext.BaseDirectory;

        var data = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrainArena");
        Directory.CreateDirectory(data);

        // Sync static web assets from the sealed bundle; keep user uploads intact.
        var wwwSrc = Path.Combine(bundleResources, "wwwroot");
        var wwwDst = Path.Combine(data, "wwwroot");
        if (Directory.Exists(wwwSrc))
            SyncWwwroot(wwwSrc, wwwDst);

        foreach (var name in new[] { "appsettings.json", "appsettings.Production.json", "appsettings.Development.json" })
        {
            var src = Path.Combine(bundleResources, name);
            var dst = Path.Combine(data, name);
            if (File.Exists(src) && !File.Exists(dst))
                File.Copy(src, dst);
        }

        return data;
    }

    private static void SyncWwwroot(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            if (rel.StartsWith("uploads" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase)
                || string.Equals(rel, "uploads", StringComparison.OrdinalIgnoreCase))
                continue;

            var target = Path.Combine(destDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
