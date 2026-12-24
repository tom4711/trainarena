using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TrainArena.Hosting;

namespace TrainArena.Pages.Admin;

/// <summary>
/// PIN sign-in for devices other than the host machine. What needs the sign-in is decided by
/// <see cref="AdminPolicy"/>. No antiforgery token: the form changes nothing without the PIN, and
/// <see cref="CrossOriginGuard"/> already rejects posts from other sites.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
public sealed class LoginModel(AdminAccess access) : PageModel
{
    public bool PinConfigured => access.PinConfigured;
    public string ReturnUrl { get; private set; } = "/";
    public string? ErrorMessage { get; private set; }

    public void OnGet(string? returnUrl) => ReturnUrl = LocalOrHome(returnUrl);

    public IActionResult OnPost(string? pin, string? returnUrl)
    {
        ReturnUrl = LocalOrHome(returnUrl);
        var result = access.TryLogin(HttpContext, pin);
        if (result == LoginResult.Ok)
        {
            return LocalRedirect(ReturnUrl);
        }

        ErrorMessage = result switch
        {
            LoginResult.LockedOut => "Zu viele Fehlversuche. Bitte eine Minute warten.",
            LoginResult.NoPinConfigured => "Es ist keine PIN eingerichtet.",
            _ => "PIN falsch.",
        };
        Response.StatusCode = result == LoginResult.LockedOut
            ? StatusCodes.Status429TooManyRequests
            : StatusCodes.Status401Unauthorized;
        return Page();
    }

    /// <summary>Only local paths, so the sign-in cannot redirect to another site.</summary>
    private string LocalOrHome(string? url) => Url.IsLocalUrl(url) ? url : "/";
}
