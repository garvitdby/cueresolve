using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;

namespace CueResolve.Domain.Organizations;

public class Invite : ITenantOwned
{
    public const int MaxUsesLimit = 100;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required OrganizationRole Role { get; init; }
    /// <summary>Only a hash is kept, so a leaked database does not leak working links.</summary>
    public required string TokenHash { get; init; }
    public required int MaxUses { get; init; }
    public int UseCount { get; set; }
    public required Guid CreatedByUserId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>One rule for both memory and SQL, so the two cannot drift apart.</summary>
    public static Expression<Func<Invite, bool>> IsUsableAt(DateTimeOffset now) =>
        invite => invite.RevokedAt == null && invite.ExpiresAt > now && invite.UseCount < invite.MaxUses;

    /// <summary>An Admin link hands over full control, so it always admits one person only.</summary>
    public static int AllowedUses(OrganizationRole role, int requested) =>
        role == OrganizationRole.Admin ? 1 : Math.Clamp(requested, 1, MaxUsesLimit);

    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
