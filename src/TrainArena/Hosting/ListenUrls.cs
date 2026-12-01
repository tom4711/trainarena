using System.Net;
using System.Net.Sockets;

namespace TrainArena.Hosting;

/// <summary>Picks the listen URL and remembers the browser URL in <c>listen.url</c> for a second instance.</summary>
internal static class ListenUrls
{
    private const string FileName = "listen.url";
    private const string DefaultBrowserUrl = "http://127.0.0.1:5175/";

    public static string Pick(string preferred)
    {
        // Prefer ASPNETCORE_URLS / --urls already applied by the host; this only picks a free port
        // when the configured default is busy (common after a previous TrainArena still runs).
        if (!Uri.TryCreate(preferred.Replace("0.0.0.0", "127.0.0.1"), UriKind.Absolute, out var uri)
            || !uri.IsLoopback && uri.Host != "0.0.0.0" && uri.Host != "*")
        {
            // Non-standard URL — leave as-is.
            return preferred;
        }

        var host = preferred.Contains("0.0.0.0", StringComparison.Ordinal) ? "0.0.0.0" : uri.Host;
        var startPort = uri.Port > 0 ? uri.Port : 5175;
        for (var p = startPort; p < startPort + 20; p++)
        {
            if (IsPortFree(p))
                return $"http://{host}:{p}";
        }

        return preferred;
    }

    public static string ToBrowserUrl(string listenUrl)
    {
        if (!Uri.TryCreate(listenUrl.Replace("0.0.0.0", "127.0.0.1").Replace("[::]", "127.0.0.1"),
                UriKind.Absolute, out var uri))
            return DefaultBrowserUrl;

        return $"http://127.0.0.1:{uri.Port}/";
    }

    public static string ReadFile(string dataRoot)
    {
        try
        {
            var path = Path.Combine(dataRoot, FileName);
            if (File.Exists(path))
                return File.ReadAllText(path).Trim();
        }
        catch
        {
            // ignore
        }

        return DefaultBrowserUrl;
    }

    public static void WriteFile(string dataRoot, string browserUrl)
    {
        try
        {
            File.WriteAllText(Path.Combine(dataRoot, FileName), browserUrl + Environment.NewLine);
        }
        catch
        {
            // ignore
        }
    }

    private static bool IsPortFree(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
