using System.Threading.RateLimiting;
using CueResolve.Api.Proxy;

namespace CueResolve.Api.Security;

public static class RateLimits
{
    public const string SignIn = "sign-in";
    public const int SignInPerMinute = 20;
    public const string Invites = "invites";
    // Generous because a whole cast may join from one venue's Wi-Fi, and tokens are far too long to guess.
    private const int InvitesPerMinute = 60;
    public const string CallSheets = "call-sheets";
    public const int AllPerMinute = 300;
    private const int PhotosPerMinute = 3000;

    /// <summary>Marks an endpoint that one page asks many times. It is counted apart, so that looking at photos does not use up everything else.</summary>
    public sealed class Photos;

    public static IServiceCollection AddRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path == ProxySecretMiddleware.HealthPath
                    ? RateLimitPartition.GetNoLimiter("health")
                    : context.GetEndpoint()?.Metadata.GetMetadata<Photos>() is not null
                        ? PerMinute(context, PhotosPerMinute, "photos ")
                        : PerMinute(context, AllPerMinute));
            options.AddPolicy(SignIn, context => PerMinute(context, SignInPerMinute));
            options.AddPolicy(Invites, context => PerMinute(context, InvitesPerMinute));
            options.AddPolicy(CallSheets, context => PerMinute(context, InvitesPerMinute));
        });

    // The Worker always overwrites this header, so it can be trusted once the proxy secret has matched.
    private static RateLimitPartition<string> PerMinute(HttpContext context, int limit, string kind = "") =>
        RateLimitPartition.GetFixedWindowLimiter(
            kind + context.Request.Headers["X-Client-IP"],
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
}
