using System.Linq.Expressions;

namespace CueResolve.Domain.Organizations;

public class Invite : ITenantOwned
{
    public const int MaxUsesLimit = 100;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required OrganizationRole Role { get; init; }
    /// <summary>Set on a personal link, which joins one known person.</summary>
    public Guid? ContactId { get; init; }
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

    /// <summary>An Admin link hands over full control, and a personal link is for one person, so both work once.</summary>
    public static int AllowedUses(OrganizationRole role, bool isPersonal, int requested) =>
        role == OrganizationRole.Admin || isPersonal ? 1 : Math.Clamp(requested, 1, MaxUsesLimit);
}
