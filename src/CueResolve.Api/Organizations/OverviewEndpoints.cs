using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Organizations;

/// <param name="Contacts">Null, like the other counts, when the caller's role may not see it.</param>
public record OverviewResponse(
    string TimeZone, int Members, int? Contacts, int? ContactsNotJoined, int? ActiveInvites, int Productions, bool HasOwnPhone);

public static class OverviewEndpoints
{
    public static void MapOverviewEndpoints(this IEndpointRouteBuilder organization) =>
        organization.MapGet("/overview", Get).WithName("GetOverview");

    private static async Task<OverviewResponse> Get(
        ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var userId = user.UserId();
        var seesContacts = tenant.Role?.CanViewContacts() == true;
        var seesInvites = tenant.Role?.CanManageInvites() == true;
        return new OverviewResponse(
            await db.Organizations.Select(o => o.TimeZone).SingleAsync(ct),
            await db.OrganizationMembers.CountAsync(ct),
            seesContacts ? await db.Contacts.CountAsync(ct) : null,
            seesContacts ? await db.Contacts.CountAsync(c => c.UserId == null, ct) : null,
            seesInvites ? await db.Invites.CountAsync(Invite.IsUsableAt(DateTimeOffset.UtcNow), ct) : null,
            await db.Productions.CountAsync(ct),
            await db.Contacts.AnyAsync(c => c.UserId == userId && c.Phone != null, ct));
    }
}
