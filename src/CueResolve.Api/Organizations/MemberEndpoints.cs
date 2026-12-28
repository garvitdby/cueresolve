using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Organizations;

/// <param name="Email">Only filled in for people who manage invites.</param>
public record MemberResponse(Guid Id, string Name, string? Email, OrganizationRole Role, bool IsYou);

public record ChangeRoleRequest(OrganizationRole Role);

public static class MemberEndpoints
{
    public static void MapMemberEndpoints(this IEndpointRouteBuilder organization)
    {
        var members = organization.MapGroup("/members");
        members.MapGet("", List).WithName("ListMembers");
        members.MapDelete("/me", Leave).WithName("LeaveOrganization")
            .ProducesProblem(StatusCodes.Status409Conflict);
        members.MapPatch("/{memberId:guid}", ChangeRole).WithName("ChangeMemberRole")
            .RequireAuthorization(OrganizationPolicies.ManageMembers).ProducesProblem(StatusCodes.Status409Conflict);
        members.MapDelete("/{memberId:guid}", Remove).WithName("RemoveMember")
            .RequireAuthorization(OrganizationPolicies.ManageMembers).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<List<MemberResponse>> List(
        ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var userId = user.UserId();
        var showEmail = tenant.Role?.CanManageInvites() == true;
        return await db.OrganizationMembers
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { Member = m, User = u })
            .OrderBy(x => x.User.DisplayName).ThenBy(x => x.Member.Id)
            .Select(x => new MemberResponse(
                x.Member.Id, x.User.DisplayName, showEmail ? x.User.Email : null, x.Member.Role, x.Member.UserId == userId))
            .ToListAsync(ct);
    }

    private static Task<Results<NoContent, NotFound, ProblemHttpResult>> ChangeRole(
        Guid memberId, ChangeRoleRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Change(db, m => m.Id == memberId, async member =>
        {
            if (member.Role == request.Role) return;
            db.Record(user.UserId(), ActivityAction.RoleChanged, await Name(db, member, ct), request.Role, member.Role);
            member.Role = request.Role;
            // They may still hold links that give more access than their new role allows.
            await RevokeInvites(db.Invites.Where(i => i.CreatedByUserId == member.UserId), ct);
        }, keepsAdmin: request.Role == OrganizationRole.Admin, ct);

    private static Task<Results<NoContent, NotFound, ProblemHttpResult>> Remove(
        Guid memberId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        Change(db, m => m.Id == memberId, async member =>
        {
            db.Remove(member);
            // Removing yourself by ID is the same as leaving.
            if (member.UserId == user.UserId()) db.Record(member.UserId, ActivityAction.MemberLeft);
            else db.Record(user.UserId(), ActivityAction.MemberRemoved, await Name(db, member, ct));
            await UnlinkContact(db, member.UserId, ct);
            // Otherwise they could come straight back through a shared link.
            await RevokeInvites(db.Invites, ct);
        }, keepsAdmin: false, ct);

    private static Task<Results<NoContent, NotFound, ProblemHttpResult>> Leave(
        ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var userId = user.UserId();
        return Change(db, m => m.UserId == userId, async member =>
        {
            db.Remove(member);
            db.Record(userId, ActivityAction.MemberLeft);
            await UnlinkContact(db, userId, ct);
            await RevokeInvites(db.Invites.Where(i => i.CreatedByUserId == userId), ct);
        }, keepsAdmin: false, ct);
    }

    /// <summary>Changes one member while the organization is locked, so it can never lose its last admin.</summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Change(
        AppDbContext db, System.Linq.Expressions.Expression<Func<OrganizationMember, bool>> which,
        Func<OrganizationMember, Task> change, bool keepsAdmin, CancellationToken ct)
    {
        var found = false;
        var changed = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);

            var member = await db.OrganizationMembers.SingleOrDefaultAsync(which, ct);
            found = member is not null;
            if (member is null) return false;

            if (member.Role == OrganizationRole.Admin && !keepsAdmin
                && !await db.OrganizationMembers.AnyAsync(m => m.Role == OrganizationRole.Admin && m.Id != member.Id, ct))
                return false;

            await change(member);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (changed) return TypedResults.NoContent();
        return found
            ? TypedResults.Problem("An organization needs at least one admin. Make someone else an admin first.", statusCode: 409)
            : TypedResults.NotFound();
    }

    private static Task<string> Name(AppDbContext db, OrganizationMember member, CancellationToken ct) =>
        db.Users.Where(u => u.Id == member.UserId).Select(u => u.DisplayName).SingleAsync(ct);

    /// <summary>The group keeps its record of the person; only the login goes.</summary>
    private static Task<int> UnlinkContact(AppDbContext db, Guid userId, CancellationToken ct) =>
        db.Contacts.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UserId, (Guid?)null), ct);

    private static Task<int> RevokeInvites(IQueryable<Invite> invites, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return invites.Where(i => i.RevokedAt == null).ExecuteUpdateAsync(set => set.SetProperty(i => i.RevokedAt, now), ct);
    }
}
