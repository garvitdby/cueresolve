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
    private const int AllPerMinute = 300;

    public static IServiceCollection AddRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path == ProxySecretMiddleware.HealthPath
                    ? RateLimitPartition.GetNoLimiter("health")
                    : PerMinute(context, AllPerMinute));
            options.AddPolicy(SignIn, context => PerMinute(context, SignInPerMinute));
            options.AddPolicy(Invites, context => PerMinute(context, InvitesPerMinute));
            options.AddPolicy(CallSheets, context => PerMinute(context, InvitesPerMinute));
        });

    // The Worker always overwrites this header, so it can be trusted once the proxy secret has matched.
    private static RateLimitPartition<string> PerMinute(HttpContext context, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Request.Headers["X-Client-IP"].ToString(),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
}
