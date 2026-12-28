using CueResolve.Domain.Organizations;

namespace CueResolve.UnitTests;

public class InviteTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1, 0, false, true)]
    [InlineData(1, 1, false, true)]
    [InlineData(1, 2, false, false)] // used up
    [InlineData(0, 0, false, false)] // expires exactly now
    [InlineData(-1, 0, false, false)]
    [InlineData(1, 0, true, false)]
    public void Usable_until_expired_used_up_or_revoked(int expiresInMinutes, int used, bool revoked, bool usable)
    {
        var invite = new Invite
        {
            Role = OrganizationRole.Cast,
            TokenHash = "x",
            MaxUses = 2,
            UseCount = used,
            CreatedByUserId = Guid.NewGuid(),
            CreatedAt = Now.AddDays(-1),
            ExpiresAt = Now.AddMinutes(expiresInMinutes),
            RevokedAt = revoked ? Now.AddHours(-1) : null,
        };
        Assert.Equal(usable, Invite.IsUsableAt(Now).Compile()(invite));
    }

    [Theory]
    [InlineData(OrganizationRole.Admin, false, 50, 1)]
    [InlineData(OrganizationRole.Cast, true, 50, 1)]
    [InlineData(OrganizationRole.Cast, false, 50, 50)]
    [InlineData(OrganizationRole.Cast, false, 0, 1)]
    [InlineData(OrganizationRole.Cast, false, 1000, 100)]
    public void Uses_are_limited(OrganizationRole role, bool isPersonal, int requested, int allowed) =>
        Assert.Equal(allowed, Invite.AllowedUses(role, isPersonal, requested));

    [Fact]
    public void Tokens_are_unique_and_safe_in_a_link()
    {
        var token = Invite.NewToken();
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.NotEqual(token, Invite.NewToken());
        Assert.Equal(64, Invite.Hash(token).Length);
    }
}
