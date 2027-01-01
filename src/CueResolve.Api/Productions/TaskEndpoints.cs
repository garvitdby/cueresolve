using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Productions;

/// <summary>Every member can read this, so it must never hold contact details beyond the name.</summary>
/// <param name="ContactId">For assigning the task. Null for members who do not manage tasks.</param>
public record TaskResponse(
    Guid Id, string Title, Department Department, TaskItemStatus Status, DateOnly? DueOn, string? Note,
    string? AssigneeName, bool IsYours, Guid? ContactId);

public record TaskRequest(
    [Required] string Title, Department Department, Guid? ContactId, DateOnly? DueOn,
    [MaxLength(TaskItem.NoteMaxLength)] string? Note);

/// <summary>Only what differs between the two is changed, so an edit cannot undo what someone else changed meanwhile.</summary>
/// <param name="From">The task as the form showed it when it was opened.</param>
public record TaskChangeRequest(TaskRequest From, TaskRequest To);

public record TaskStatusRequest(TaskItemStatus Status);

public record OwnTaskResponse(Guid ProductionId, string ProductionTitle, TaskResponse Task);

/// <param name="HasMore">Whether there are later tasks than these.</param>
public record OwnTasksResponse(IReadOnlyList<OwnTaskResponse> Tasks, bool HasMore);

public static class TaskEndpoints
{
    public const int MaxTasks = 500;
    public const int MaxOwnTasks = 5;

    public static void MapTaskEndpoints(this IEndpointRouteBuilder productions)
    {
        var tasks = productions.MapGroup("/{productionId:guid}/tasks");
        tasks.MapGet("", List).WithName("ListTasks");
        // Separate from the other details, so moving a task cannot undo someone else's edit. Also open to its assignee.
        tasks.MapPut("/{taskId:guid}/status", SetStatus).WithName("SetTaskStatus");

        var managed = tasks.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageTasks);
        managed.MapPost("", Create).WithName("CreateTask")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{taskId:guid}", Update).WithName("UpdateTask")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{taskId:guid}", Delete).WithName("DeleteTask");
    }

    public static void MapOwnTaskEndpoint(this IEndpointRouteBuilder organization) =>
        organization.MapGet("/my-tasks", ListOwn).WithName("GetMyTasks");

    /// <summary>The caller's next unfinished tasks in every current production.</summary>
    private static async Task<OwnTasksResponse> ListOwn(
        ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var userId = user.UserId();
        var showIds = tenant.Role?.CanManageTasks() == true;
        var found = await (
            from t in db.TaskItems
            join c in db.Contacts on t.ContactId equals c.Id
            join p in db.Productions on t.ProductionId equals p.Id
            where c.UserId == userId && t.Status != TaskItemStatus.Done
                && p.Status != ProductionStatus.Finished && p.Status != ProductionStatus.Cancelled
            orderby t.DueOn == null, t.DueOn, t.Id
            select new OwnTaskResponse(p.Id, p.Title, new TaskResponse(
                t.Id, t.Title, t.Department, t.Status, t.DueOn, t.Note, c.Name, true, showIds ? t.ContactId : null)))
            .Take(MaxOwnTasks + 1).ToListAsync(ct);
        return new(found.Take(MaxOwnTasks).ToList(), found.Count > MaxOwnTasks);
    }

    /// <summary>Unfinished ones by due date, then finished ones with the latest first.</summary>
    private static async Task<Results<Ok<List<TaskResponse>>, NotFound>> List(
        Guid productionId, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        var userId = user.UserId();
        var showIds = tenant.Role?.CanManageTasks() == true;
        return TypedResults.Ok(await (
            from t in db.TaskItems
            where t.ProductionId == productionId
            join c in db.Contacts on t.ContactId equals c.Id into contacts
            from c in contacts.DefaultIfEmpty()
            orderby t.FinishedAt != null, t.FinishedAt descending, t.DueOn == null, t.DueOn, t.Id
            select new TaskResponse(
                t.Id, t.Title, t.Department, t.Status, t.DueOn, t.Note,
                c == null ? null : c.Name, c != null && c.UserId == userId, showIds ? t.ContactId : null))
            .ToListAsync(ct));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Create(
        Guid productionId, TaskRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanTitle(request.Title, out var title)) return InvalidTitle();

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            (problem, _) = await Add(db, productionId, request, title, user, ct);
            if (problem is not null) return false;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>Adds a task to the caller's own save. Needs the organization lock and a cleaned title.</summary>
    internal static async Task<(ProblemHttpResult? Problem, TaskItem? Task)> Add(
        AppDbContext db, Guid productionId, TaskRequest request, string title, ClaimsPrincipal user, CancellationToken ct)
    {
        var production = await ProductionTitle(db, productionId, ct);
        if (production is null) return (TypedResults.Problem("This production no longer exists.", statusCode: 404), null);
        if (await db.TaskItems.CountAsync(t => t.ProductionId == productionId, ct) >= MaxTasks)
            return (TypedResults.Problem($"A production can have up to {MaxTasks} tasks.", statusCode: 409), null);
        if (await CheckAssignee(db, productionId, request.ContactId, ct) is { } problem) return (problem, null);

        var task = new TaskItem
        {
            ProductionId = productionId,
            Title = title,
            Department = request.Department,
            ContactId = request.ContactId,
            DueOn = request.DueOn,
            Note = ContactDetails.CleanNote(request.Note),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(task);
        db.Record(user.UserId(), ActivityAction.TaskAdded, title, productionTitle: production);
        return (null, task);
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid productionId, Guid taskId, TaskChangeRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (from, to) = (request.From, request.To);
        if (!TryCleanTitle(to.Title, out var title)) return InvalidTitle();

        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var task = await Find(db, productionId, taskId, ct);
            if (task is null) problem = TypedResults.Problem("This task no longer exists.", statusCode: 404);
            // Left alone, a finished task may keep someone who has left the team.
            else problem = to.ContactId == from.ContactId ? null : await CheckAssignee(db, productionId, to.ContactId, ct);
            if (task is null || problem is not null) return false;

            if (to.Title != from.Title) task.Title = title;
            if (to.Department != from.Department) task.Department = to.Department;
            if (to.ContactId != from.ContactId) task.ContactId = to.ContactId;
            if (to.DueOn != from.DueOn) task.DueOn = to.DueOn;
            if (to.Note != from.Note) task.Note = ContactDetails.CleanNote(to.Note);
            if (db.ChangeTracker.HasChanges())
                db.Record(user.UserId(), ActivityAction.TaskChanged, task.Title, productionTitle: await ProductionTitle(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult>> SetStatus(
        Guid productionId, Guid taskId, TaskStatusRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant,
        CancellationToken ct)
    {
        var (isFound, isAllowed) = (false, false);
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var task = await Find(db, productionId, taskId, ct);
            isFound = task is not null;
            if (task is null) return false;
            var userId = user.UserId();
            isAllowed = tenant.Role?.CanManageTasks() == true
                || await db.Contacts.AnyAsync(c => c.Id == task.ContactId && c.UserId == userId, ct);
            if (!isAllowed) return false;

            var wasDone = task.Status == TaskItemStatus.Done;
            task.MoveTo(request.Status, DateTimeOffset.UtcNow);
            var isDone = task.Status == TaskItemStatus.Done;
            if (wasDone != isDone)
            {
                if (wasDone && !await IsInTeam(db, productionId, task.ContactId, ct)) task.ContactId = null;
                db.Record(userId, isDone ? ActivityAction.TaskFinished : ActivityAction.TaskReopened, task.Title,
                    productionTitle: await ProductionTitle(db, productionId, ct));
            }
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        if (!isFound) return TypedResults.NotFound();
        return isAllowed ? TypedResults.NoContent() : TypedResults.Forbid();
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        Guid productionId, Guid taskId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var task = await Find(db, productionId, taskId, ct);
            if (task is null) return false;
            db.Remove(task);
            db.Record(user.UserId(), ActivityAction.TaskDeleted, task.Title,
                productionTitle: await ProductionTitle(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static Task<TaskItem?> Find(AppDbContext db, Guid productionId, Guid taskId, CancellationToken ct) =>
        db.TaskItems.SingleOrDefaultAsync(t => t.Id == taskId && t.ProductionId == productionId, ct);

    private static Task<string?> ProductionTitle(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);

    private static Task<bool> IsInTeam(AppDbContext db, Guid productionId, Guid? contactId, CancellationToken ct) =>
        db.ProductionMembers.AnyAsync(m => m.ProductionId == productionId && m.ContactId == contactId, ct);

    private static async Task<ProblemHttpResult?> CheckAssignee(
        AppDbContext db, Guid productionId, Guid? contactId, CancellationToken ct) =>
        contactId is null || await IsInTeam(db, productionId, contactId, ct)
            ? null
            : TypedResults.Problem("This person is not in the production's team any more. Choose someone else.", statusCode: 409);

    internal static bool TryCleanTitle(string input, out string title)
    {
        title = ContactDetails.CleanName(input);
        return title.Length is > 0 and <= TaskItem.TitleMaxLength;
    }

    internal static ValidationProblem InvalidTitle() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["title"] = [$"Enter a title of up to {TaskItem.TitleMaxLength} characters."],
    });
}
