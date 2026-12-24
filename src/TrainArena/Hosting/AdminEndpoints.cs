using System.Net;

namespace TrainArena.Hosting;

/// <summary>
/// PIN sign-in page for devices other than the host machine. What needs the sign-in is decided by
/// <see cref="AdminPolicy"/>.
/// </summary>
public static class AdminEndpoints
{
    public const string LoginPath = "/admin/login";

    public static WebApplication MapAdminLogin(this WebApplication app)
    {
        app.MapGet(LoginPath, (HttpContext context, AdminAccess access, string? returnUrl) =>
            Results.Content(Page(access.PinConfigured, SafeReturnUrl(returnUrl), null), "text/html; charset=utf-8"))
            .AllowAnonymous();

        app.MapPost(LoginPath, async (HttpContext context, AdminAccess access) =>
        {
            var form = await context.Request.ReadFormAsync();
            var returnUrl = SafeReturnUrl(form["returnUrl"]);
            var result = access.TryLogin(context, form["pin"]);
            if (result == LoginResult.Ok)
            {
                return Results.Redirect(returnUrl);
            }

            var error = result switch
            {
                LoginResult.LockedOut => "Zu viele Fehlversuche. Bitte eine Minute warten.",
                LoginResult.NoPinConfigured => "Es ist keine PIN eingerichtet.",
                _ => "PIN falsch.",
            };
            return Results.Content(Page(access.PinConfigured, returnUrl, error), "text/html; charset=utf-8",
                statusCode: result == LoginResult.LockedOut ? StatusCodes.Status429TooManyRequests : StatusCodes.Status401Unauthorized);
        }).DisableAntiforgery().AllowAnonymous();

        return app;
    }

    /// <summary>Only local paths, so the sign-in page cannot redirect to another site.</summary>
    internal static string SafeReturnUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) && !url.StartsWith("/\\", StringComparison.Ordinal)
            ? url
            : "/";

    private static string Page(bool pinConfigured, string returnUrl, string? error)
    {
        var body = pinConfigured
            ? $"""
               <p>Host und Editor sind nur am Host-Rechner frei. Auf anderen Geräten bitte die Admin-PIN eingeben.</p>
               <form method="post" action="{LoginPath}" class="login-form">
                 <input type="hidden" name="returnUrl" value="{WebUtility.HtmlEncode(returnUrl)}" />
                 <label for="pin">Admin-PIN</label>
                 <input id="pin" name="pin" type="password" inputmode="numeric" autocomplete="current-password" autofocus required />
                 <button type="submit">Anmelden</button>
               </form>
               {(error is null ? "" : $"<p class=\"status is-error\" role=\"alert\">{WebUtility.HtmlEncode(error)}</p>")}
               """
            : """
              <p>Host und Editor sind nur am Host-Rechner erreichbar.</p>
              <p>Für den Zugriff von anderen Geräten beim Start eine PIN setzen, z.&nbsp;B. <code>TRAINARENA_ADMIN_PIN=482913</code>.</p>
              """;
        return $"""
            <!DOCTYPE html>
            <html lang="de">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <link rel="icon" href="/assets/brand/favicon.png?v=20261008" type="image/png" />
              <title>TrainArena — Anmeldung</title>
              <script src="/js/theme.js"></script>
              <link rel="stylesheet" href="/css/theme.css" />
              <link rel="stylesheet" href="/css/host.css" />
            </head>
            <body>
              <main class="host admin-login">
                <div class="brand-row">
                  <img class="brand-mark" src="/assets/brand/logo-icon.png?v=20261008" width="64" height="64" alt="TrainArena" />
                  <h1>TrainArena</h1>
                </div>
                <section class="panel">
                  <h2>Host-Zugang</h2>
                  {body}
                  <p class="hint">Mitspielen? <a href="/player/">Zum Spieler-Beitritt</a></p>
                </section>
              </main>
            </body>
            </html>
            """;
    }
}
