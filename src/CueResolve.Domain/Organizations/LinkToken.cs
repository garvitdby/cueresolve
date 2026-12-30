using System.Security.Cryptography;
using System.Text;

namespace CueResolve.Domain.Organizations;

/// <summary>The secret part of a private link. Only its hash is stored, so a leaked database does not leak working links.</summary>
public static class LinkToken
{
    public static string New() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
