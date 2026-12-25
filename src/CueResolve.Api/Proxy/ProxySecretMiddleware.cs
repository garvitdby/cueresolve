using System.Security.Cryptography;
using System.Text;

namespace CueResolve.Api.Proxy;

/// <summary>
/// Only the Cloudflare Worker may call the API, so forwarded headers are trusted
/// only after the shared secret matches. The check is skipped when no secret is configured (local development).
/// </summary>
public class ProxySecretMiddleware(RequestDelegate next, IConfiguration config)
{
    public const string ConfigKey = "Proxy:Secret";
    public const string SecretHeader = "X-Proxy-Secret";
    public const string HealthPath = "/health";

    private readonly byte[] _expected = Encoding.UTF8.GetBytes(config[ConfigKey] ?? "");

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path == HealthPath)
        {
            await next(context);
            return;
        }

        if (_expected.Length > 0)
        {
            var actual = Encoding.UTF8.GetBytes(context.Request.Headers[SecretHeader].ToString());
            if (!CryptographicOperations.FixedTimeEquals(actual, _expected))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        var forwardedHost = context.Request.Headers["X-Forwarded-Host"].ToString();
        if (forwardedHost.Length > 0)
        {
            context.Request.Host = new HostString(forwardedHost);
            // Local development runs over plain http and has no secret.
            if (_expected.Length > 0) context.Request.Scheme = Uri.UriSchemeHttps;
        }

        await next(context);
    }
}
