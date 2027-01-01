using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Inventory;
using CueResolve.Api.Organizations;
using CueResolve.Api.Scheduling;
using CueResolve.Api.Scripts;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Productions;

/// <param name="TeamSize">People, not entries: someone in two departments counts once.</param>
/// <param name="IsYours">Whether the caller is in the team.</param>
public record ProductionResponse(
    Guid Id, string Title, string? Description, ProductionStatus Status, DateOnly? OpensOn, DateOnly? ClosesOn,
    int TeamSize, bool IsYours);

/// <summary>Every member can read this, so it must never hold contact details beyond the name.</summary>
/// <param name="ContactId">For calling people to events. Null for members who do not manage the schedule.</param>
public record TeamEntryResponse(Guid Id, string Name, Department Department, string? JobTitle, bool IsYou, Guid? ContactId);

/// <param name="OpenTasks">How many tasks are not finished.</param>
public record ProductionDetailResponse(ProductionResponse Production, IReadOnlyList<TeamEntryResponse> Team, int OpenTasks);

public record ProductionRequest(
    [Required] string Title, [MaxLength(Production.DescriptionMaxLength)] string? Description,
    ProductionStatus Status, DateOnly? OpensOn, DateOnly? ClosesOn);

public static class ProductionEndpoints
{
    public const int MaxProductions = 200;

    public static void MapProductionEndpoints(this IEndpointRouteBuilder organization)
    {
        var productions = organization.MapGroup("/productions");
        productions.MapGet("", List).WithName("ListProductions");
        productions.MapGet("/{productionId:guid}", Get).WithName("GetProduction");

        var managed = productions.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageProductions);
        managed.MapPost("", Create).WithName("CreateProduction").ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{productionId:guid}", Update).WithName("UpdateProduction");
        managed.MapDelete("/{productionId:guid}", Delete).WithName("DeleteProduction").ProducesProblem(StatusCodes.Status409Conflict);
        productions.MapTeamEndpoints();
        productions.MapTaskEndpoints();
        productions.MapScriptEndpoints();
        productions.MapCastingEndpoints();
        productions.MapCueEndpoints();
        productions.MapReportListEndpoint();
        organization.MapOwnTaskEndpoint();
    }

    private static async Task<List<ProductionResponse>> List(ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        await Read(db, db.Productions.OrderBy(p => p.Title).ThenBy(p => p.Id), user.UserId()).ToListAsync(ct);

    private static async Task<Results<Ok<ProductionDetailResponse>, NotFound>> Get(
        Guid productionId, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var showIds = tenant.Role?.CanManageSchedule() == true;
        var userId = user.UserId();
        var production = await Read(db, db.Productions.Where(p => p.Id == productionId), userId).SingleOrDefaultAsync(ct);
        if (production is null) return TypedResults.NotFound();
        var team = await db.ProductionMembers.Where(m => m.ProductionId == productionId)
            .Join(db.Contacts, m => m.ContactId, c => c.Id, (m, c) => new { Entry = m, Contact = c })
            .OrderBy(x => x.Contact.Name).ThenBy(x => x.Entry.Id)
            .Select(x => new TeamEntryResponse(
                x.Entry.Id, x.Contact.Name, x.Entry.Department, x.Entry.JobTitle, x.Contact.UserId == userId,
                showIds ? x.Contact.Id : null))
            .ToListAsync(ct);
        var openTasks = await db.TaskItems.CountAsync(t => t.ProductionId == productionId && t.Status != TaskItemStatus.Done, ct);
        return TypedResults.Ok(new ProductionDetailResponse(production, team, openTasks));
    }

    private static async Task<Results<Created<ProductionResponse>, ValidationProblem, ProblemHttpResult>> Create(
        ProductionRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var production = new Production { Title = "", CreatedAt = DateTimeOffset.UtcNow };
        var errors = Apply(request, production);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);
        if (await db.Productions.CountAsync(ct) >= MaxProductions)
            return TypedResults.Problem($"An organization can have up to {MaxProductions} productions.", statusCode: 409);

        db.Add(production);
        db.Record(user.UserId(), ActivityAction.ProductionCreated, productionTitle: production.Title);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created((string?)null, new ProductionResponse(
            production.Id, production.Title, production.Description, production.Status,
            production.OpensOn, production.ClosesOn, 0, false));
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> Update(
        Guid productionId, ProductionRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var production = await db.Productions.SingleOrDefaultAsync(p => p.Id == productionId, ct);
        if (production is null) return TypedResults.NotFound();
        var errors = Apply(request, production);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);
        if (db.ChangeTracker.HasChanges())
            db.Record(user.UserId(), ActivityAction.ProductionChanged, productionTitle: production.Title);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Delete(
        Guid productionId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        ProblemHttpResult? stillOut = null;
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var production = await db.Productions.SingleOrDefaultAsync(p => p.Id == productionId, ct);
            if (production is null) return false;
            stillOut = await LendingEndpoints.CheckReturned(db, db.ItemLoans.Where(l => l.ProductionId == productionId), ct);
            if (stillOut is not null) return false;
            db.Remove(production); // Its team, events, tasks and reservations go with it.
            db.Record(user.UserId(), ActivityAction.ProductionDeleted, productionTitle: production.Title);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        if (stillOut is not null) return stillOut;
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static IQueryable<ProductionResponse> Read(AppDbContext db, IQueryable<Production> productions, Guid userId) =>
        productions.Select(p => new ProductionResponse(
            p.Id, p.Title, p.Description, p.Status, p.OpensOn, p.ClosesOn,
            db.ProductionMembers.Where(m => m.ProductionId == p.Id).Select(m => m.ContactId).Distinct().Count(),
            db.ProductionMembers.Any(m => m.ProductionId == p.Id
                && db.Contacts.Any(c => c.Id == m.ContactId && c.UserId == userId))));

    private static Dictionary<string, string[]> Apply(ProductionRequest request, Production production)
    {
        var errors = new Dictionary<string, string[]>();
        var title = ContactDetails.CleanName(request.Title);
        if (title.Length is 0 or > Production.TitleMaxLength)
            errors["title"] = [$"Enter a title of up to {Production.TitleMaxLength} characters."];
        if (!Production.AreInOrder(request.OpensOn, request.ClosesOn))
            errors["closesOn"] = ["The closing date cannot be before the opening date."];
        if (errors.Count > 0) return errors;

        (production.Title, production.Description) = (title, ContactDetails.CleanNote(request.Description));
        (production.Status, production.OpensOn, production.ClosesOn) = (request.Status, request.OpensOn, request.ClosesOn);
        return errors;
    }
}
