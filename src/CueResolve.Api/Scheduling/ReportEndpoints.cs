using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Productions;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Scheduling;

/// <summary>Only for people who manage reports. Times are what a clock shows in the organization's time zone.</summary>
/// <param name="OpensAt">The earliest call. Nothing can be recorded before it.</param>
/// <param name="IsOpen">Whether attendance and the report can be changed now.</param>
public record EventReportResponse(
    Guid EventId, Guid ProductionId, string ProductionTitle, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt,
    string? VenueName, bool IsCancelled, DateTime OpensAt, bool IsOpen,
    IReadOnlyList<AttendanceResponse> People, ReportDetails Report, IReadOnlyList<ReportNoteResponse> Notes);

/// <param name="StartsAt">When they were called.</param>
public record AttendanceResponse(
    Guid ContactId, string Name, DateTime StartsAt, CallReply? Reply, Attendance? Attendance, int? MinutesLate);

public record ReportDetails(
    DateTime? StartedAt, DateTime? EndedAt,
    [MaxLength(RehearsalReport.TextMaxLength)] string? WorkDone,
    [MaxLength(RehearsalReport.TextMaxLength)] string? Notes,
    [MaxLength(RehearsalReport.TextMaxLength)] string? Incidents);

/// <param name="Task">The task made from it, while that exists.</param>
public record ReportNoteResponse(Guid Id, Department Department, string Text, ReportNoteTaskResponse? Task);

public record ReportNoteTaskResponse(string Title, TaskItemStatus Status);

/// <param name="Attendance">Null clears it.</param>
/// <param name="MinutesLate">Only for someone who was late, and optional then.</param>
public record AttendanceRequest(Attendance? Attendance, [Range(1, EventCall.MaxMinutesLate)] int? MinutesLate);

/// <summary>Only what differs between the two is changed, and refused when it is no longer as in the first.</summary>
/// <param name="From">What each field said when its edit began.</param>
public record ReportChangeRequest(ReportDetails From, ReportDetails To);

public record ReportNoteRequest(Department Department, [Required, MaxLength(ReportNote.TextMaxLength)] string Text);

/// <summary>Like a change to the report.</summary>
public record ReportNoteChangeRequest(ReportNoteRequest From, ReportNoteRequest To);

public record ReportSummaryResponse(
    Guid EventId, EventType Type, string? Title, DateTime StartsAt, DateTime EndsAt, int Called, int Present, int Late, int Absent,
    int Excused, bool HasIncidents);

/// <param name="HasMore">Whether there are older ones than these.</param>
public record ReportListResponse(IReadOnlyList<ReportSummaryResponse> Reports, bool HasMore);

public static class ReportEndpoints
{
    /// <summary>For one event.</summary>
    public const int MaxNotes = 100;
    public const int MaxListed = 50;

    public static void MapReportEndpoints(this IEndpointRouteBuilder events)
    {
        var report = events.MapGroup("/{eventId:guid}").RequireAuthorization(OrganizationPolicies.ManageReports);
        report.MapGet("/report", Get).WithName("GetReport");
        report.MapPut("/report", Update).WithName("UpdateReport")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        report.MapPut("/calls/{contactId:guid}/attendance", SetAttendance).WithName("SetAttendance")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        report.MapPost("/attendance/rest-present", SetRestPresent).WithName("SetRestPresent")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        report.MapPost("/report/notes", AddNote).WithName("AddReportNote")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        report.MapPut("/report/notes/{noteId:guid}", UpdateNote).WithName("UpdateReportNote")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        report.MapDelete("/report/notes/{noteId:guid}", DeleteNote).WithName("DeleteReportNote")
            .ProducesProblem(StatusCodes.Status404NotFound);
        // Also a change to tasks, which needs its own permission.
        report.MapPost("/report/notes/{noteId:guid}/task", MakeTask).RequireAuthorization(OrganizationPolicies.ManageTasks)
            .WithName("MakeTaskFromNote")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    public static void MapReportListEndpoint(this IEndpointRouteBuilder productions) =>
        productions.MapGet("/{productionId:guid}/reports", List)
            .RequireAuthorization(OrganizationPolicies.ManageReports).WithName("ListReports");

    /// <summary>Events with attendance, a report or a note.</summary>
    internal static Expression<Func<ScheduledEvent, bool>> HasReport(AppDbContext db) => e =>
        db.EventCalls.Any(c => c.EventId == e.Id && c.Attendance != null)
        || db.RehearsalReports.Any(r => r.EventId == e.Id)
        || db.ReportNotes.Any(n => n.EventId == e.Id);

    private static async Task<Results<Ok<EventReportResponse>, NotFound>> Get(Guid eventId, AppDbContext db, CancellationToken ct)
    {
        var zone = await EventEndpoints.Zone(db, ct);
        var found = await (
            from e in db.ScheduledEvents
            where e.Id == eventId
            join p in db.Productions on e.ProductionId equals p.Id
            join v in db.Venues on e.VenueId equals v.Id into venues
            from v in venues.DefaultIfEmpty()
            select new { Event = e, Production = p.Title, Venue = v == null ? null : v.Name }).AsNoTracking().SingleOrDefaultAsync(ct);
        if (found is null) return TypedResults.NotFound();

        var scheduled = found.Event;
        var people = await (
            from call in db.EventCalls
            where call.EventId == eventId
            join c in db.Contacts on call.ContactId equals c.Id
            select new { c.Id, c.Name, Call = call }).AsNoTracking().ToListAsync(ct);
        var report = await db.RehearsalReports.AsNoTracking().SingleOrDefaultAsync(r => r.EventId == eventId, ct);
        var notes = await (
            from n in db.ReportNotes
            where n.EventId == eventId
            join t in db.TaskItems on n.TaskId equals t.Id into tasks
            from t in tasks.DefaultIfEmpty()
            orderby n.Id
            select new ReportNoteResponse(n.Id, n.Department, n.Text, t == null ? null : new(t.Title, t.Status))).ToListAsync(ct);
        var opensAt = OpensAt(scheduled, people.Select(p => p.Call.CallOffset), zone);

        return TypedResults.Ok(new EventReportResponse(
            eventId, scheduled.ProductionId, found.Production, scheduled.Type, scheduled.Title,
            WallClock.FromMoment(scheduled.StartsAt, zone), WallClock.FromMoment(scheduled.EndsAt, zone), found.Venue,
            scheduled.IsCancelled, WallClock.FromMoment(opensAt, zone), !scheduled.IsCancelled && opensAt <= DateTimeOffset.UtcNow,
            people.Select(p => new { p.Id, p.Name, p.Call, StartsAt = EventCall.StartsAt(scheduled.StartsAt, p.Call.CallOffset, zone) })
                .OrderBy(p => p.StartsAt).ThenBy(p => p.Name).ThenBy(p => p.Id)
                .Select(p => new AttendanceResponse(
                    p.Id, p.Name, WallClock.FromMoment(p.StartsAt, zone), p.Call.Reply, p.Call.Attendance, p.Call.MinutesLate)).ToList(),
            new ReportDetails(OnClock(report?.StartedAt, zone), OnClock(report?.EndedAt, zone), report?.WorkDone, report?.Notes, report?.Incidents),
            notes));
    }

    /// <summary>The latest first.</summary>
    private static async Task<Results<Ok<ReportListResponse>, NotFound>> List(Guid productionId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        var zone = await EventEndpoints.Zone(db, ct);
        var found = await db.ScheduledEvents
            .Where(e => e.ProductionId == productionId).Where(HasReport(db))
            .OrderByDescending(e => e.StartsAt).ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.Type,
                e.Title,
                e.StartsAt,
                e.EndsAt,
                HasIncidents = db.RehearsalReports.Any(r => r.EventId == e.Id && r.Incidents != null),
            })
            .Take(MaxListed + 1).ToListAsync(ct);
        var ids = found.Select(e => e.Id).ToList();
        var attendance = (await db.EventCalls.Where(c => ids.Contains(c.EventId))
            .GroupBy(c => new { c.EventId, c.Attendance }).Select(g => new { g.Key.EventId, g.Key.Attendance, Count = g.Count() })
            .ToListAsync(ct)).ToLookup(c => c.EventId);
        return TypedResults.Ok(new ReportListResponse(
            found.Take(MaxListed).Select(e =>
            {
                int Count(Attendance kind) => attendance[e.Id].Where(c => c.Attendance == kind).Sum(c => c.Count);
                return new ReportSummaryResponse(
                    e.Id, e.Type, e.Title, WallClock.FromMoment(e.StartsAt, zone), WallClock.FromMoment(e.EndsAt, zone),
                    attendance[e.Id].Sum(c => c.Count), Count(Attendance.Present), Count(Attendance.Late), Count(Attendance.Absent),
                    Count(Attendance.Excused), e.HasIncidents);
            }).ToList(), found.Count > MaxListed));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid eventId, ReportChangeRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (from, to) = (request.From, request.To);
        var problem = await Change(db, user, eventId, true, async (scheduled, zone) =>
        {
            var report = await db.RehearsalReports.SingleOrDefaultAsync(r => r.EventId == eventId, ct);
            var isNew = report is null;
            report ??= new RehearsalReport { EventId = eventId };

            var saved = new ReportDetails(
                OnClock(report.StartedAt, zone), OnClock(report.EndedAt, zone), report.WorkDone, report.Notes, report.Incidents);
            if (IsStale(from.StartedAt, to.StartedAt, saved.StartedAt) || IsStale(from.EndedAt, to.EndedAt, saved.EndedAt)
                || IsStale(from.WorkDone, to.WorkDone, saved.WorkDone) || IsStale(from.Notes, to.Notes, saved.Notes)
                || IsStale(from.Incidents, to.Incidents, saved.Incidents)) return Stale();

            if (to.StartedAt != from.StartedAt)
            {
                if (!TryTime(to.StartedAt, scheduled, zone, out var startedAt)) return WrongTime();
                report.StartedAt = startedAt;
            }
            if (to.EndedAt != from.EndedAt)
            {
                if (!TryTime(to.EndedAt, scheduled, zone, out var endedAt)) return WrongTime();
                report.EndedAt = endedAt;
            }
            if (report.EndedAt <= report.StartedAt)
                return TypedResults.Problem("The actual end must be after the actual start.", statusCode: 409);
            if (to.WorkDone != from.WorkDone) report.WorkDone = ContactDetails.CleanNote(to.WorkDone);
            if (to.Notes != from.Notes) report.Notes = ContactDetails.CleanNote(to.Notes);
            if (to.Incidents != from.Incidents) report.Incidents = ContactDetails.CleanNote(to.Incidents);

            if (isNew && !report.IsEmpty) db.Add(report);
            if (!isNew && report.IsEmpty) db.Remove(report);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> SetAttendance(
        Guid eventId, Guid contactId, AttendanceRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        // Clearing is always possible, so that someone can be taken off an event that was cancelled.
        var problem = await Change(db, user, eventId, request.Attendance is not null, async (_, _) =>
        {
            var call = await db.EventCalls.SingleOrDefaultAsync(c => c.EventId == eventId && c.ContactId == contactId, ct);
            if (call is null) return TypedResults.Problem("This person is not called to this event any more.", statusCode: 404);
            call.Attend(request.Attendance, request.MinutesLate);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>Marks everyone as present who was called by now and has no attendance yet.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> SetRestPresent(
        Guid eventId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Change(db, user, eventId, true, async (scheduled, zone) =>
        {
            foreach (var call in await db.EventCalls.Where(c => c.EventId == eventId && c.Attendance == null).ToListAsync(ct))
                if (EventCall.StartsAt(scheduled.StartsAt, call.CallOffset, zone) <= DateTimeOffset.UtcNow) call.Attend(Attendance.Present, null);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> AddNote(
        Guid eventId, ReportNoteRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (ContactDetails.CleanNote(request.Text) is not { } text) return NoText();
        var problem = await Change(db, user, eventId, true, async (_, _) =>
        {
            if (await db.ReportNotes.CountAsync(n => n.EventId == eventId, ct) >= MaxNotes)
                return TypedResults.Problem($"A report can have up to {MaxNotes} notes for departments.", statusCode: 409);
            db.Add(new ReportNote { EventId = eventId, Department = request.Department, Text = text });
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> UpdateNote(
        Guid eventId, Guid noteId, ReportNoteChangeRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (from, to) = (request.From, request.To);
        if (ContactDetails.CleanNote(to.Text) is not { } text) return NoText();
        var problem = await Change(db, user, eventId, true, async (_, _) =>
        {
            if (await FindNote(db, eventId, noteId, ct) is not { } note) return NoteGone();
            if (IsStale(from.Text, to.Text, note.Text) || (from.Department != to.Department && from.Department != note.Department)) return Stale();
            if (to.Text != from.Text) note.Text = text;
            if (to.Department != from.Department) note.Department = to.Department;
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>A task made from it stays.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteNote(
        Guid eventId, Guid noteId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Change(db, user, eventId, false, async (_, _) =>
        {
            if (await FindNote(db, eventId, noteId, ct) is not { } note) return NoteGone();
            db.Remove(note);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> MakeTask(
        Guid eventId, Guid noteId, TaskRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TaskEndpoints.TryCleanTitle(request.Title, out var title)) return TaskEndpoints.InvalidTitle();
        // Allowed for a cancelled event too: the note is there, and work can still come from it.
        var problem = await Change(db, user, eventId, false, async (scheduled, _) =>
        {
            if (await FindNote(db, eventId, noteId, ct) is not { } note) return NoteGone();
            if (note.TaskId is not null) return TypedResults.Problem("This note already has a task.", statusCode: 409);
            var (refusal, task) = await TaskEndpoints.Add(db, scheduled.ProductionId, request, title, user, ct);
            note.TaskId = task?.Id;
            return refusal;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <param name="needsOpen">Whether the event must have begun and not be cancelled.</param>
    private static Task<ProblemHttpResult?> Change(
        AppDbContext db, ClaimsPrincipal user, Guid eventId, bool needsOpen,
        Func<ScheduledEvent, TimeZoneInfo, Task<ProblemHttpResult?>> work, CancellationToken ct) =>
        CallSheetEndpoints.Change(db, eventId, async (scheduled, production, zone) =>
        {
            if (needsOpen)
            {
                if (scheduled.IsCancelled) return TypedResults.Problem("This event was cancelled.", statusCode: 409);
                var offsets = await db.EventCalls.Where(c => c.EventId == eventId).Select(c => c.CallOffset).ToListAsync(ct);
                if (OpensAt(scheduled, offsets, zone) > DateTimeOffset.UtcNow)
                    return TypedResults.Problem("This event has not begun yet.", statusCode: 409);
            }
            if (await work(scheduled, zone) is { } problem) return problem;
            // Made of many small changes, and never with names or text, because the log has other readers.
            if (db.ChangeTracker.HasChanges())
                await db.RecordOncePerHour(user.UserId(), ActivityAction.ReportChanged, production, ct);
            return null;
        }, ct);

    private static DateTimeOffset OpensAt(ScheduledEvent scheduled, IEnumerable<int?> offsets, TimeZoneInfo zone) =>
        offsets.Select(offset => EventCall.StartsAt(scheduled.StartsAt, offset, zone)).Append(scheduled.StartsAt).Min();

    private static DateTime? OnClock(DateTimeOffset? moment, TimeZoneInfo zone) =>
        moment is { } at ? WallClock.FromMoment(at, zone) : null;

    /// <summary>False for a time that does not exist or is more than a day away from the event.</summary>
    private static bool TryTime(DateTime? wall, ScheduledEvent scheduled, TimeZoneInfo zone, out DateTimeOffset? moment)
    {
        moment = null;
        if (wall is null) return true;
        if (!WallClock.TryToMoment(wall.Value, zone, out var at)) return false;
        moment = at;
        return at > scheduled.StartsAt.AddDays(-1) && at < scheduled.EndsAt.AddDays(1);
    }

    private static Task<ReportNote?> FindNote(AppDbContext db, Guid eventId, Guid noteId, CancellationToken ct) =>
        db.ReportNotes.SingleOrDefaultAsync(n => n.Id == noteId && n.EventId == eventId, ct);

    private static ProblemHttpResult NoteGone() => TypedResults.Problem("This note no longer exists.", statusCode: 404);

    /// <summary>Whether a changed field was changed by someone else too. Both may have made the same change.</summary>
    private static bool IsStale<T>(T from, T to, T saved) =>
        !Equals(from, to) && !Equals(from, saved) && !Equals(to, saved);

    private static ProblemHttpResult Stale() =>
        TypedResults.Problem("Someone else changed this meanwhile. Look at it again, then save.", statusCode: 409);

    private static ProblemHttpResult WrongTime() =>
        TypedResults.Problem("The actual times must be real times close to the event.", statusCode: 409);

    private static ValidationProblem NoText() => EventEndpoints.Invalid("text", "Write a note first.");
}
