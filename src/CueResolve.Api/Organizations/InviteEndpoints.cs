using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using CueResolve.Api.Activity;
using CueResolve.Api.Contacts;
using CueResolve.Api.Security;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Organizations;

/// <param name="ContactName">Who a personal link is for; null on a shared link.</param>
public record InviteResponse(
    Guid Id, OrganizationRole Role, int UseCount, int MaxUses, DateTimeOffset ExpiresAt, string CreatedBy, string? ContactName);

/// <param name="ContactId">Makes a personal link for this contact, which works once.</param>
public record CreateInviteRequest(
    OrganizationRole Role, [AllowedValues(1, 7, 30)] int ExpiresInDays, [Range(1, Invite.MaxUsesLimit)] int MaxUses,
    Guid? ContactId = null);

/// <param name="Token">Shown this once; only its hash is stored.</param>
public record CreatedInviteResponse(Guid Id, string Token);

public record InviteTokenRequest([Required, MaxLength(100)] string Token);

public record InvitePreviewResponse(string OrganizationName, OrganizationRole Role);

public record AcceptedInviteResponse(Guid OrganizationId);

public static class InviteEndpoints
{
    /// <summary>For people who manage an organization's invites.</summary>
    public static void MapInviteEndpoints(this IEndpointRouteBuilder organization)
    {
        var invites = organization.MapGroup("/invites").RequireAuthorization(OrganizationPolicies.ManageInvites);
        invites.MapGet("", List).WithName("ListInvites");
        invites.MapPost("", Create).WithName("CreateInvite").ProducesProblem(StatusCodes.Status409Conflict);
        invites.MapDelete("/{inviteId:guid}", Revoke).WithName("RevokeInvite");
    }

    /// <summary>For the person who received a link. The token travels in the body to stay out of URL logs.</summary>
    public static void MapInviteLinkEndpoints(this IEndpointRouteBuilder app)
    {
        var links = app.MapGroup("/api/invites").RequireRateLimiting(RateLimits.Invites);
        links.MapPost("/preview", Preview).AllowAnonymous().WithName("PreviewInvite");
        links.MapPost("/accept", Accept).WithName("AcceptInvite");
    }

    private static async Task<List<InviteResponse>> List(AppDbContext db, CancellationToken ct) =>
        await db.Invites
            .Where(Invite.IsUsableAt(DateTimeOffset.UtcNow))
            .OrderByDescending(i => i.CreatedAt)
            .Join(db.Users, i => i.CreatedByUserId, u => u.Id,
                (i, u) => new InviteResponse(i.Id, i.Role, i.UseCount, i.MaxUses, i.ExpiresAt, u.DisplayName,
                    db.Contacts.Where(c => c.Id == i.ContactId).Select(c => c.Name).FirstOrDefault()))
            .ToListAsync(ct);

    private static async Task<Results<Created<CreatedInviteResponse>, ForbidHttpResult, NotFound, ProblemHttpResult>> Create(
        CreateInviteRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (tenant.Role?.CanInvite(request.Role) != true) return TypedResults.Forbid();
        Contact? contact = null;
        if (request.ContactId is not null)
        {
            contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == request.ContactId, ct);
            if (contact is null) return TypedResults.NotFound();
            if (contact.UserId is not null)
                return TypedResults.Problem("This person has already joined.", statusCode: 409);
        }

        var token = LinkToken.New();
        var now = DateTimeOffset.UtcNow;
        var invite = new Invite
        {
            Role = request.Role,
            ContactId = request.ContactId,
            TokenHash = LinkToken.Hash(token),
            MaxUses = Invite.AllowedUses(request.Role, request.ContactId is not null, request.MaxUses),
            CreatedByUserId = user.UserId(),
            CreatedAt = now,
            ExpiresAt = now.AddDays(request.ExpiresInDays),
        };
        db.Add(invite);
        db.Record(user.UserId(), ActivityAction.InviteCreated, contact?.Name, request.Role);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created((string?)null, new CreatedInviteResponse(invite.Id, token));
    }

    private static async Task<Results<NoContent, NotFound>> Revoke(
        Guid inviteId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var revoked = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var now = DateTimeOffset.UtcNow;
            var invite = await db.Invites.Where(Invite.IsUsableAt(now)).SingleOrDefaultAsync(i => i.Id == inviteId, ct);
            if (invite is null) return false;
            invite.RevokedAt = now;
            var contact = await db.Contacts.Where(c => c.Id == invite.ContactId).Select(c => c.Name).SingleOrDefaultAsync(ct);
            db.Record(user.UserId(), ActivityAction.InviteRevoked, contact, invite.Role);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        // A link that had already stopped working is left as it is.
        return revoked || await db.Invites.AnyAsync(i => i.Id == inviteId, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<InvitePreviewResponse>, NotFound>> Preview(
        InviteTokenRequest request, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var invite = await ByToken(db, request.Token).Where(Invite.IsUsableAt(DateTimeOffset.UtcNow)).SingleOrDefaultAsync(ct);
        if (invite is null) return TypedResults.NotFound();

        tenant.Enter(invite.OrganizationId);
        var name = await db.Organizations.Select(o => o.Name).SingleAsync(ct);
        return TypedResults.Ok(new InvitePreviewResponse(name, invite.Role));
    }

    private static async Task<Results<Ok<AcceptedInviteResponse>, NotFound>> Accept(
        InviteTokenRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var invite = await ByToken(db, request.Token).SingleOrDefaultAsync(ct);
        if (invite is null) return TypedResults.NotFound();

        tenant.Enter(invite.OrganizationId);
        var userId = user.UserId();
        var accepted = await db.OrganizationMembers.AnyAsync(m => m.UserId == userId, ct);
        if (!accepted)
        {
            try
            {
                accepted = await db.InTransaction(async () =>
                {
                    await db.LockOrganization(ct);
                    // One conditional update, so parallel requests cannot go past the limit.
                    var now = DateTimeOffset.UtcNow;
                    var claimed = await db.Invites.Where(i => i.Id == invite.Id).Where(Invite.IsUsableAt(now))
                        .ExecuteUpdateAsync(set => set.SetProperty(i => i.UseCount, i => i.UseCount + 1), ct);
                    if (claimed == 0) return false;

                    db.Add(new OrganizationMember { UserId = userId, Role = invite.Role, JoinedAt = now });
                    if (!await ContactLinking.Link(db, userId, invite.ContactId, now, ct)) return false;
                    db.Record(userId, ActivityAction.MemberJoined, role: invite.Role);
                    await db.SaveChangesAsync(ct);
                    return true;
                }, ct);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // A double click: the other request added them, and rolling back returned this use.
                accepted = await db.OrganizationMembers.AnyAsync(m => m.UserId == userId, ct);
                if (!accepted) throw;
            }
        }
        return accepted ? TypedResults.Ok(new AcceptedInviteResponse(invite.OrganizationId)) : TypedResults.NotFound();
    }

    private static IQueryable<Invite> ByToken(AppDbContext db, string token)
    {
        var hash = LinkToken.Hash(token);
        return db.Invites.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking().Where(i => i.TokenHash == hash);
    }
}
