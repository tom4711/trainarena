using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.SignalR;

namespace TrainArena.Hosting;

/// <summary>
/// Authorization policy "Admin": host machine or PIN sign-in, decided by <see cref="AdminAccess"/>.
/// It is also the fallback policy, so a new endpoint is protected until it is explicitly opened to
/// players with <c>AllowAnonymous()</c> (#95).
/// </summary>
public static class AdminPolicy
{
    public const string Name = "Admin";
    private const string LoginPath = "/admin/login"; // Pages/Admin/Login.cshtml

    public static IServiceCollection AddAdminPolicy(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(Name, policy => policy.AddRequirements(new AdminRequirement(IsFallback: false)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().AddRequirements(new AdminRequirement(IsFallback: true)).Build());
        services.AddSingleton<IAuthorizationHandler, AdminRequirementHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AdminDeniedHandler>();
        return services;
    }

    private sealed record AdminRequirement(bool IsFallback) : IAuthorizationRequirement;

    private sealed class AdminRequirementHandler(AdminAccess access) : AuthorizationHandler<AdminRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
        {
            var allowed = context.Resource switch
            {
                HttpContext http => access.IsAdmin(http),
                // SignalR also runs the fallback policy for every hub method without an own rule and ignores
                // AllowAnonymous there. Whoever is connected already passed the rule of the hub endpoint.
                HubInvocationContext hub => requirement.IsFallback
                    || (hub.Context.GetHttpContext() is { } http && access.IsAdmin(http)),
                _ => false,
            };
            if (allowed)
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Pages lead to the PIN sign-in, the API and form posts get a 403.</summary>
    private sealed class AdminDeniedHandler : IAuthorizationMiddlewareResultHandler
    {
        public async Task HandleAsync(
            RequestDelegate next,
            HttpContext context,
            AuthorizationPolicy policy,
            PolicyAuthorizationResult authorizeResult)
        {
            // The fallback policy also runs when no endpoint matched; that stays a plain 404.
            if (authorizeResult.Succeeded || context.GetEndpoint() is null)
            {
                await next(context);
                return;
            }

            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                || !HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = "Nur am Host-Rechner oder nach PIN-Anmeldung." });
                return;
            }

            var returnUrl = context.Request.Path + context.Request.QueryString;
            context.Response.Redirect($"{LoginPath}?returnUrl={Uri.EscapeDataString(returnUrl)}");
        }
    }
}
