namespace TrainArena.Hosting;

/// <summary>
/// Headers for static files. Uploads come from users: older versions stored them under any
/// extension, so whatever is still there may be shown as an image but never runs as a web page (#99).
/// </summary>
internal static class StaticFileHeaders
{
    public static StaticFileOptions Options => new()
    {
        OnPrepareResponse = file =>
        {
            if (file.Context.Request.Path.StartsWithSegments("/uploads", StringComparison.OrdinalIgnoreCase))
            {
                file.Context.Response.Headers.XContentTypeOptions = "nosniff";
                file.Context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            }
        },
    };
}
