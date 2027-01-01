using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Productions;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Productions;

public record AddTeamEntryRequest(Guid ContactId, Department Department, string? JobTitle);

public record ChangeTeamEntryRequest(Department Department, string? JobTitle);

public static class TeamEndpoints
{
    public const int MaxEntries = 300;

    public static void MapTeamEndpoints(this IEndpointRouteBuilder productions)
    {
        var team = productions.MapGroup("/{productionId:guid}/team").RequireAuthorization(OrganizationPolicies.ManageTeams);
        team.MapPost("", Add).WithName("AddTeamEntry")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        team.MapPut("/{entryId:guid}", Update).WithName("UpdateTeamEntry")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        team.MapDelete("/{entryId:guid}", Remove).WithName("RemoveTeamEntry");
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Add(
        Guid productionId, AddTeamEntryRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanJobTitle(request.JobTitle, out var jobTitle)) return InvalidJobTitle();

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var title = await Title(db, productionId, ct);
            var name = await db.Contacts.Where(c => c.Id == request.ContactId).Select(c => c.Name).SingleOrDefaultAsync(ct);
            if (title is null || name is null)
            {
                problem = TypedResults.Problem(
                    title is null ? "This production no longer exists." : "This contact no longer exists.", statusCode: 404);
                return false;
            }
            if (await db.ProductionMembers.CountAsync(m => m.ProductionId == productionId, ct) >= MaxEntries)
            {
                problem = TypedResults.Problem($"A team can have up to {MaxEntries} entries.", statusCode: 409);
                return false;
            }
            if (await IsTaken(db, productionId, request.ContactId, request.Department, ct))
            {
                problem = AlreadyThere(name);
                return false;
            }
            db.Add(new ProductionMember
            {
                ProductionId = productionId,
                ContactId = request.ContactId,
                Department = request.Department,
                JobTitle = jobTitle,
            });
            db.Record(user.UserId(), ActivityAction.TeamMemberAdded, name, productionTitle: title);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid productionId, Guid entryId, ChangeTeamEntryRequest request, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        if (!TryCleanJobTitle(request.JobTitle, out var jobTitle)) return InvalidJobTitle();

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var entry = await db.ProductionMembers.SingleOrDefaultAsync(m => m.Id == entryId && m.ProductionId == productionId, ct);
            if (entry is null)
            {
                problem = TypedResults.Problem("This person is no longer in the team.", statusCode: 404);
                return false;
            }
            var name = await Name(db, entry, ct);
            if (entry.Department != request.Department
                && await IsTaken(db, productionId, entry.ContactId, request.Department, ct))
            {
                problem = AlreadyThere(name);
                return false;
            }
            (entry.Department, entry.JobTitle) = (request.Department, jobTitle);
            if (db.ChangeTracker.HasChanges())
                db.Record(user.UserId(), ActivityAction.TeamMemberChanged, name, productionTitle: await Title(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, NotFound>> Remove(
        Guid productionId, Guid entryId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var removed = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var entry = await db.ProductionMembers.SingleOrDefaultAsync(m => m.Id == entryId && m.ProductionId == productionId, ct);
            if (entry is null) return false;
            db.Remove(entry);
            await EndDuties(db, entry, ct);
            db.Record(user.UserId(), ActivityAction.TeamMemberRemoved, await Name(db, entry, ct),
                productionTitle: await Title(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return removed ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    /// <summary>
    /// Someone who has left the whole team is not expected at its future events, and their unfinished tasks and their characters need someone else.
    /// Past events and finished tasks keep their record.
    /// </summary>
    private static async Task EndDuties(AppDbContext db, ProductionMember entry, CancellationToken ct)
    {
        if (await db.ProductionMembers.AnyAsync(
            m => m.ProductionId == entry.ProductionId && m.ContactId == entry.ContactId && m.Id != entry.Id, ct)) return;
        var now = DateTimeOffset.UtcNow;
        var future = db.ScheduledEvents.Where(e => e.ProductionId == entry.ProductionId && e.StartsAt > now);
        await db.EventCalls.Where(c => c.ContactId == entry.ContactId && c.Attendance == null && future.Any(e => e.Id == c.EventId))
            .ExecuteDeleteAsync(ct);
        await db.TaskItems
            .Where(t => t.ProductionId == entry.ProductionId && t.ContactId == entry.ContactId && t.Status != TaskItemStatus.Done)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.ContactId, (Guid?)null), ct);
        var characters = db.Characters.Where(c => c.ProductionId == entry.ProductionId);
        await db.Castings.Where(c => c.ContactId == entry.ContactId && characters.Any(x => x.Id == c.CharacterId))
            .ExecuteDeleteAsync(ct);
    }

    private static Task<string?> Title(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);

    private static Task<string> Name(AppDbContext db, ProductionMember entry, CancellationToken ct) =>
        db.Contacts.Where(c => c.Id == entry.ContactId).Select(c => c.Name).SingleAsync(ct);

    private static Task<bool> IsTaken(
        AppDbContext db, Guid productionId, Guid contactId, Department department, CancellationToken ct) =>
        db.ProductionMembers.AnyAsync(
            m => m.ProductionId == productionId && m.ContactId == contactId && m.Department == department, ct);

    private static bool TryCleanJobTitle(string? input, out string? jobTitle)
    {
        jobTitle = ContactDetails.CleanName(input);
        if (jobTitle.Length == 0) jobTitle = null;
        return jobTitle is null || jobTitle.Length <= ProductionMember.JobTitleMaxLength;
    }

    private static ProblemHttpResult AlreadyThere(string name) =>
        TypedResults.Problem($"{name} is already in that department.", statusCode: 409);

    private static ValidationProblem InvalidJobTitle() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["jobTitle"] = [$"Use up to {ProductionMember.JobTitleMaxLength} characters for the job title."],
    });
}
