using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using CueResolve.Infrastructure.Identity;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Auth;

public static class AuthSetup
{
    public const string ClientIdKey = "Google:ClientId";
    public const string ClientSecretKey = "Google:ClientSecret";
    public const string EmailVerifiedClaim = "email_verified";
    public const string FailedUrl = "/?signIn=failed";

    public static void AddAuth(this IServiceCollection services, IConfiguration config)
    {
        services.AddIdentityCore<AppUser>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        var auth = services.AddAuthentication(IdentityConstants.ApplicationScheme);
        auth.AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "cueresolve";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            // This is an API: answer with a status code, not a redirect to a login page.
            options.Events.OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden);
        });

        // Google's handler fails every request when it has no client ID, so local runs without one skip it.
        if (!string.IsNullOrEmpty(config[ClientIdKey]))
        {
            auth.AddGoogle(options =>
            {
                config.GetSection("Google").Bind(options);
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.ClaimActions.MapJsonKey(EmailVerifiedClaim, "email_verified");
                options.CallbackPath = "/api/auth/google/callback";
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.Events.OnRemoteFailure = context =>
                {
                    context.Response.Redirect(FailedUrl);
                    context.HandleResponse();
                    return Task.CompletedTask;
                };
            });
        }

        // Every endpoint needs a signed-in user unless it opts out with AllowAnonymous.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    private static Task SetStatus(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
