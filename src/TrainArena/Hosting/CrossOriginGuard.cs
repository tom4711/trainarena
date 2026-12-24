namespace TrainArena.Hosting;

/// <summary>
/// Rejects requests that another website triggers in the browser of the host or a player (#98).
/// The admin area trusts the IP address of the host machine, and any page open there shares it.
/// Checked are requests that change something and the game hub; browsers state the calling site in
/// <c>Origin</c> or <c>Sec-Fetch-Site</c>, programs without a browser send neither and pass.
/// </summary>
public static class CrossOriginGuard
{
    public static IApplicationBuilder UseCrossOriginGuard(this IApplicationBuilder app, PathString hubPath) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var isChecked = request.Path.StartsWithSegments(hubPath, StringComparison.OrdinalIgnoreCase)
                || !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method));
            if (isChecked && !IsSameOrigin(request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = "Aufruf von einer fremden Webseite abgelehnt." });
                return;
            }

            await next(context);
        });

    public static bool IsSameOrigin(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            // The scheme is not compared: behind a TLS proxy the app itself is called via http.
            return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && request.Host.HasValue
                && string.Equals(uri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase)
                && (request.Host.Port is null ? uri.IsDefaultPort : request.Host.Port == uri.Port);
        }

        var site = request.Headers["Sec-Fetch-Site"].ToString();
        return site is "" or "same-origin" or "none";
    }
}
