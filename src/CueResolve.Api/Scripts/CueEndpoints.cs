using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Scripts;

/// <param name="LostLine">Set when the cue needs a place: the line it was on, which a new version no longer has.
/// <c>LineId</c> is then only a line near where it was.</param>
public record CueResponse(
    Guid Id, Guid LineId, CueType Type, decimal Number, CuePlace Place, string? Word, string? StandbyNote, string? GoNote, string? LostLine);

public record CueRequest(
    Guid LineId, CueType Type, decimal Number, CuePlace Place, [MaxLength(Cue.WordMaxLength)] string? Word,
    [MaxLength(Cue.NoteMaxLength)] string? StandbyNote, [MaxLength(Cue.NoteMaxLength)] string? GoNote);

/// <summary>Only what differs between the two is changed, so an edit cannot undo what someone else changed meanwhile.</summary>
/// <param name="From">The cue as the form showed it when it was opened.</param>
/// <param name="GivesPlace">Whether this puts a cue that needs a place on the line in <c>To</c>.</param>
public record CueChangeRequest(CueRequest From, CueRequest To, bool GivesPlace = false);

public static class CueEndpoints
{
    public const int MaxCues = 2000;

    public static void MapCueEndpoints(this IEndpointRouteBuilder productions)
    {
        var cues = productions.MapGroup("/{productionId:guid}/cues");
        cues.MapGet("", List).WithName("ListCues");

        var managed = cues.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageScripts);
        managed.MapPost("", Create).WithName("CreateCue")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/{cueId:guid}", Update).WithName("UpdateCue")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{cueId:guid}", Delete).WithName("DeleteCue").ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>The cues of the published script, by number. Their place in it comes from the script itself.</summary>
    private static async Task<Results<Ok<List<CueResponse>>, NotFound>> List(Guid productionId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        return TypedResults.Ok(await Responses(OfCurrentVersion(db, productionId), ct));
    }

    public static Task<List<CueResponse>> Responses(IQueryable<Cue> cues, CancellationToken ct) =>
        cues.OrderBy(c => c.Number).ThenBy(c => c.Id)
            .Select(c => new CueResponse(c.Id, c.LineId, c.Type, c.Number, c.Place, c.Word, c.StandbyNote, c.GoNote, c.LostLine)).ToListAsync(ct);

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Create(
        Guid productionId, CueRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!Cue.IsPossible(request.Number)) return InvalidNumber();
        var problem = await Edit(db, user, productionId, async () =>
        {
            if (await FindVersion(db, productionId, request.LineId, ct) is not { } versionId) return LineGone();
            if (await IsTaken(db, versionId, request, ct)) return Taken(request);
            if (await db.Cues.CountAsync(c => c.VersionId == versionId, ct) >= MaxCues)
                return Problem($"A script can have up to {MaxCues} cues.", 409);
            db.Add(new Cue
            {
                VersionId = versionId,
                LineId = request.LineId,
                Type = request.Type,
                Number = request.Number,
                Place = request.Place,
                Word = CleanWord(request.Word),
                StandbyNote = ContactDetails.CleanNote(request.StandbyNote),
                GoNote = ContactDetails.CleanNote(request.GoNote),
            });
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Update(
        Guid productionId, Guid cueId, CueChangeRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (from, to) = (request.From, request.To);
        if (!Cue.IsPossible(to.Number)) return InvalidNumber();
        var problem = await Edit(db, user, productionId, async () =>
        {
            var cue = await OfCurrentVersion(db, productionId).SingleOrDefaultAsync(c => c.Id == cueId, ct);
            if (cue is null) return CueGone();
            if (request.GivesPlace && cue.LostLine is null) return Problem("Someone else already gave this cue a place. Close this and look again.", 409);
            if (request.GivesPlace || to.LineId != from.LineId)
            {
                if (await FindVersion(db, productionId, to.LineId, ct) is null) return LineGone();
                cue.LineId = to.LineId;
            }
            if (request.GivesPlace) cue.LostLine = null;
            if (to.Type != from.Type) cue.Type = to.Type;
            if (to.Number != from.Number) cue.Number = to.Number;
            if (to.Place != from.Place) cue.Place = to.Place;
            if (to.Word != from.Word) cue.Word = CleanWord(to.Word);
            if (to.StandbyNote != from.StandbyNote) cue.StandbyNote = ContactDetails.CleanNote(to.StandbyNote);
            if (to.GoNote != from.GoNote) cue.GoNote = ContactDetails.CleanNote(to.GoNote);
            // What it became, which can be one person's type with another's number.
            var result = to with { Type = cue.Type, Number = cue.Number };
            return await IsTaken(db, cue.VersionId, result, ct, except: cueId) ? Taken(result) : null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(
        Guid productionId, Guid cueId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Edit(db, user, productionId, async () =>
        {
            var cue = await OfCurrentVersion(db, productionId).SingleOrDefaultAsync(c => c.Id == cueId, ct);
            if (cue is null) return CueGone();
            db.Remove(cue);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>Called when a line of a script is split, so its cues stay with their words.</summary>
    public static async Task FollowSplit(
        AppDbContext db, Guid lineId, IReadOnlyList<string> texts, IReadOnlyList<ScriptLineResponse> added, CancellationToken ct)
    {
        foreach (var cue in await db.Cues.Where(c => c.LineId == lineId).ToListAsync(ct))
        {
            var part = cue.PartAfterSplit(texts);
            if (part > 0) cue.LineId = added[part - 1].Id;
        }
    }

    private static async Task<ProblemHttpResult?> Edit(
        AppDbContext db, ClaimsPrincipal user, Guid productionId, Func<Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var production = await db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);
            problem = production is null ? Problem("This production no longer exists.", 404) : await work();
            if (problem is not null) return false;
            if (db.ChangeTracker.HasChanges()) await db.RecordOncePerHour(user.UserId(), ActivityAction.CuesChanged, production, ct);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem;
    }

    private static IQueryable<Cue> OfCurrentVersion(AppDbContext db, Guid productionId) =>
        db.Cues.Where(c => db.ScriptVersions.Any(
            v => v.Id == c.VersionId && v.ProductionId == productionId && v.Status == ScriptVersionStatus.Current));

    /// <summary>Null when the line is not in the published script.</summary>
    private static Task<Guid?> FindVersion(AppDbContext db, Guid productionId, Guid lineId, CancellationToken ct) =>
        db.ScriptVersions
            .Where(v => v.ProductionId == productionId && v.Status == ScriptVersionStatus.Current
                && db.ScriptLines.Any(l => l.Id == lineId && l.VersionId == v.Id))
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);

    private static Task<bool> IsTaken(AppDbContext db, Guid versionId, CueRequest cue, CancellationToken ct, Guid? except = null) =>
        db.Cues.AnyAsync(c => c.VersionId == versionId && c.Type == cue.Type && c.Number == cue.Number && c.Id != except, ct);

    private static string? CleanWord(string? input)
    {
        var word = ContactDetails.CleanName(input);
        return word.Length == 0 ? null : word;
    }

    private static ProblemHttpResult Taken(CueRequest cue) => Problem(
        $"{cue.Type} cue {cue.Number.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} already exists. Choose another number.", 409);

    private static ProblemHttpResult LineGone() => Problem("This line is no longer in the script.", 404);

    private static ProblemHttpResult CueGone() => Problem("This cue no longer exists.", 404);

    private static ProblemHttpResult Problem(string message, int status) => TypedResults.Problem(message, statusCode: status);

    private static ValidationProblem InvalidNumber() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["number"] = ["Enter a number from 0.01 to 9999.99, with up to two decimals."],
    });
}
