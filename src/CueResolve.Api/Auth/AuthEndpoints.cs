using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using CueResolve.Api.Security;
using CueResolve.Infrastructure.Identity;

namespace CueResolve.Api.Auth;

public record SessionUser(Guid Id, string Name, string Email);

public record SessionResponse(SessionUser? User);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapGet("/session", GetSession).AllowAnonymous().WithName("GetSession");
        auth.MapPost("/sign-out", SignOut).AllowAnonymous().WithName("SignOut");

        // Visited by the browser itself, not called by the app's API client.
        auth.MapGet("/google", StartGoogle).AllowAnonymous()
            .RequireRateLimiting(RateLimits.SignIn).ExcludeFromDescription();
        auth.MapGet("/complete", Complete).AllowAnonymous()
            .RequireRateLimiting(RateLimits.SignIn).ExcludeFromDescription();
    }

    private static async Task<SessionResponse> GetSession(ClaimsPrincipal principal, UserManager<AppUser> users)
    {
        var user = await users.GetUserAsync(principal);
        return new SessionResponse(user is null ? null : new SessionUser(user.Id, user.DisplayName, user.Email ?? ""));
    }

    private static async Task<NoContent> SignOut(SignInManager<AppUser> signIn)
    {
        await signIn.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static async Task<IResult> StartGoogle(
        string? returnUrl, SignInManager<AppUser> signIn, IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync(GoogleDefaults.AuthenticationScheme) is null)
            return Results.Problem("Google sign-in is not set up on this server.", statusCode: 503);

        var completeUrl = "/api/auth/complete" + QueryString.Create("returnUrl", LocalOrHome(returnUrl));
        var properties = signIn.ConfigureExternalAuthenticationProperties(GoogleDefaults.AuthenticationScheme, completeUrl);
        return Results.Challenge(properties, [GoogleDefaults.AuthenticationScheme]);
    }

    private static async Task<IResult> Complete(
        string? returnUrl, HttpContext context, SignInManager<AppUser> signIn, UserManager<AppUser> users)
    {
        var login = await signIn.GetExternalLoginInfoAsync();
        if (login is null) return Results.Redirect(AuthSetup.FailedUrl);
        await context.SignOutAsync(IdentityConstants.ExternalScheme);

        var user = await FindOrCreateUser(login, users);
        await signIn.SignInAsync(user, isPersistent: true);
        return Results.LocalRedirect(LocalOrHome(returnUrl));
    }

    /// <summary>People are matched by Google's permanent account ID, never by email, which can change hands.</summary>
    private static async Task<AppUser> FindOrCreateUser(ExternalLoginInfo login, UserManager<AppUser> users)
    {
        var email = login.Principal.FindFirstValue(ClaimTypes.Email);
        var name = login.Principal.FindFirstValue(ClaimTypes.Name) ?? email ?? "";
        var emailVerified = string.Equals(
            login.Principal.FindFirstValue(AuthSetup.EmailVerifiedClaim), "true", StringComparison.OrdinalIgnoreCase);
        if (name.Length > 200) name = name[..200];

        // The user name repeats the Google ID so that a sign-in cut off between the two inserts can be finished later.
        var userName = $"google-{login.ProviderKey}";
        var user = await users.FindByLoginAsync(login.LoginProvider, login.ProviderKey);
        if (user is null)
        {
            user = await users.FindByNameAsync(userName);
            if (user is null)
            {
                user = new AppUser { UserName = userName, Email = email, EmailConfirmed = emailVerified, DisplayName = name };
                ThrowIfFailed(await users.CreateAsync(user));
            }
            ThrowIfFailed(await users.AddLoginAsync(user, login));
        }

        if (user.Email != email || user.EmailConfirmed != emailVerified || user.DisplayName != name)
        {
            user.Email = email;
            user.EmailConfirmed = emailVerified;
            user.DisplayName = name;
            ThrowIfFailed(await users.UpdateAsync(user));
        }
        return user;
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not save the user: " + string.Join(", ", result.Errors.Select(e => e.Code)));
    }

    private static string LocalOrHome(string? url) => RedirectHttpResult.IsLocalUrl(url) ? url! : "/";
}
