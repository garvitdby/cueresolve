using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Scripts;

public record ScriptVersionResponse(Guid Id, string Name, ScriptVersionStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt);

/// <param name="Position">Only for the order. There are gaps between lines.</param>
public record ScriptLineResponse(Guid Id, int Position, ScriptLineKind Kind, string Text, string? Speaker);

/// <param name="Version">Null when nothing is published yet.</param>
/// <param name="Draft">Null for members who do not manage scripts, also when there is one.</param>
public record ScriptResponse(ScriptVersionResponse? Version, IReadOnlyList<ScriptLineResponse> Lines, ScriptVersionResponse? Draft);

public record ScriptVersionDetailResponse(ScriptVersionResponse Version, IReadOnlyList<ScriptLineResponse> Lines);

/// <param name="Name">The file's name. Its ending tells the format; anything unknown is read as plain text.</param>
/// <param name="NotNames">Found as speakers in the preview, but not people in the play.</param>
/// <param name="Renames">Spellings to change. Two names changed into one become one speaker.</param>
public record ImportScriptRequest(
    [Required, MaxLength(ScriptVersion.NameMaxLength)] string Name,
    [Required, MaxLength(ScriptEndpoints.MaxCharacters)] string Text,
    [MaxLength(ScriptEndpoints.MaxSpeakers)] IReadOnlyList<string> NotNames,
    [MaxLength(ScriptEndpoints.MaxSpeakers)] IReadOnlyList<RenameSpeakerRequest> Renames);

public record RenameSpeakerRequest([Required] string From, [Required] string To);

public record SpeakerResponse(string Name, int Lines);

public record ScriptLinePreview(ScriptLineKind Kind, string Text, string? Speaker);

/// <param name="Start">The first lines, to see whether it was read well.</param>
public record ScriptPreviewResponse(
    int Acts, int Scenes, int Lines, IReadOnlyList<SpeakerResponse> Speakers, IReadOnlyList<ScriptLinePreview> Start, bool HasOldHindiFont);

public record CreatedScriptResponse(Guid VersionId);

/// <param name="Text">Every line of it becomes a line of the script.</param>
public record ScriptLineRequest(ScriptLineKind Kind, [Required, MaxLength(ScriptEndpoints.MaxEditCharacters)] string Text, string? Speaker);

/// <summary>Only what differs between the two is changed, so an edit cannot undo what someone else changed meanwhile.</summary>
/// <param name="From">The line as the form showed it when it was opened.</param>
public record ScriptLineChangeRequest(ScriptLineRequest From, ScriptLineRequest To);

/// <param name="AfterId">Null adds it at the very start.</param>
public record AddScriptLineRequest(Guid? AfterId, ScriptLineRequest Line);

/// <summary>What an edit changed, so the page need not load the whole script again.</summary>
/// <param name="Lines">New or changed lines.</param>
/// <param name="RemovedId">A line that is gone.</param>
/// <param name="IsRenumbered">Every position changed, so load the script again.</param>
public record ScriptEditResponse(IReadOnlyList<ScriptLineResponse> Lines, Guid? RemovedId, bool IsRenumbered);

/// <param name="Before">Null when the line is new.</param>
/// <param name="After">Null when the line is gone.</param>
/// <param name="Cues">Those that stay on a changed line.</param>
public record ScriptChangeResponse(ScriptLinePreview? Before, ScriptLinePreview? After, IReadOnlyList<CueNameResponse> Cues);

public record CueNameResponse(CueType Type, decimal Number);

public record LostCueResponse(CueType Type, decimal Number, string Line);

/// <summary>What publishing a draft does to the published script and its cues.</summary>
/// <param name="Current">The version it replaces. Null when it is the first.</param>
/// <param name="Changes">In the order of the script, and only the first ones when there are very many.</param>
/// <param name="Cues">How many the published script has.</param>
/// <param name="LostCues">Those that will need a place.</param>
/// <param name="Deleted">The oldest version, when there are too many to keep it.</param>
/// <param name="State">To be sent when publishing, which is refused if any of this changed meanwhile.</param>
public record ScriptComparisonResponse(
    ScriptVersionResponse? Current, int Added, int Changed, int Removed, IReadOnlyList<ScriptChangeResponse> Changes, int Cues,
    IReadOnlyList<LostCueResponse> LostCues, ScriptVersionResponse? Deleted, string? State);

public static class ScriptEndpoints
{
    public const int MaxCharacters = 2_000_000;
    public const int MaxEditCharacters = 20_000;
    public const int MaxSpeakers = 1000;
    /// <summary>Not counting a draft. The oldest one is deleted, with its cues, when another is published.</summary>
    public const int MaxVersions = 10;
    public const int MaxChanges = 300;
    // Hindi takes three bytes a letter, and JSON escapes add more.
    private const int MaxRequestBytes = 8_000_000;
    private const int PreviewLines = 40;
    private const int Gap = 1000;

    public static void MapScriptEndpoints(this IEndpointRouteBuilder productions)
    {
        var script = productions.MapGroup("/{productionId:guid}/script");
        script.MapGet("", Get).WithName("GetScript");

        var managed = script.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageScripts);
        var import = managed.MapGroup("").WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        import.MapPost("/preview", Preview).WithName("PreviewScript").ProducesProblem(StatusCodes.Status400BadRequest);
        import.MapPost("/versions", Import).WithName("ImportScript").ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        managed.MapGet("/versions", ListVersions).WithName("ListScriptVersions");
        var version = managed.MapGroup("/versions/{versionId:guid}");
        version.MapGet("", GetVersion).WithName("GetScriptVersion");
        version.MapGet("/cues", ListCues).WithName("ListScriptVersionCues");
        version.MapGet("/comparison", Compare).WithName("CompareScriptDraft");
        version.MapPost("/restore", Restore).WithName("RestoreScriptVersion").ProducesProblem(StatusCodes.Status404NotFound);
        version.MapDelete("", DeleteDraft).WithName("DeleteScriptDraft");
        version.MapPost("/publish", Publish).WithName("PublishScript")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        version.MapPut("/speakers", RenameSpeaker).WithName("RenameSpeaker").ProducesProblem(StatusCodes.Status404NotFound);
        version.MapPost("/lines", AddLine).WithName("AddScriptLine")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        version.MapPut("/lines/{lineId:guid}", UpdateLine).WithName("UpdateScriptLine")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        version.MapDelete("/lines/{lineId:guid}", DeleteLine).WithName("DeleteScriptLine")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        version.MapPost("/lines/{lineId:guid}/join", JoinNext).WithName("JoinScriptLines")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<ScriptResponse>, NotFound>> Get(
        Guid productionId, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        var manages = tenant.Role?.CanManageScripts() == true;
        var versions = await db.ScriptVersions.AsNoTracking()
            .Where(v => v.ProductionId == productionId
                && (v.Status == ScriptVersionStatus.Current || (manages && v.Status == ScriptVersionStatus.Draft)))
            .ToListAsync(ct);
        var current = versions.SingleOrDefault(v => v.Status == ScriptVersionStatus.Current);
        var draft = versions.SingleOrDefault(v => v.Status == ScriptVersionStatus.Draft);
        return TypedResults.Ok(new ScriptResponse(
            current is null ? null : ToResponse(current),
            current is null ? [] : await Lines(db, current.Id, ct),
            draft is null ? null : ToResponse(draft)));
    }

    /// <summary>Those that were published, the latest first.</summary>
    private static async Task<Results<Ok<List<ScriptVersionResponse>>, NotFound>> ListVersions(Guid productionId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        var versions = await db.ScriptVersions.AsNoTracking()
            .Where(v => v.ProductionId == productionId && v.Status != ScriptVersionStatus.Draft)
            .OrderByDescending(v => v.PublishedAt).ToListAsync(ct);
        return TypedResults.Ok(versions.Select(ToResponse).ToList());
    }

    private static async Task<Results<Ok<List<CueResponse>>, NotFound>> ListCues(
        Guid productionId, Guid versionId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.ScriptVersions.AnyAsync(v => v.Id == versionId && v.ProductionId == productionId, ct)) return TypedResults.NotFound();
        return TypedResults.Ok(await CueEndpoints.Responses(db.Cues.Where(c => c.VersionId == versionId), ct));
    }

    private static async Task<Results<Ok<ScriptComparisonResponse>, NotFound>> Compare(
        Guid productionId, Guid versionId, AppDbContext db, CancellationToken ct)
    {
        var versions = await db.ScriptVersions.AsNoTracking().Where(v => v.ProductionId == productionId).ToListAsync(ct);
        if (!versions.Any(v => v.Id == versionId && v.Status == ScriptVersionStatus.Draft)) return TypedResults.NotFound();
        var current = versions.SingleOrDefault(v => v.Status == ScriptVersionStatus.Current);
        if (current is null) return TypedResults.Ok(new ScriptComparisonResponse(null, 0, 0, 0, [], 0, [], null, null));

        var comparison = await Comparison(db, current.Id, versionId, ct);
        var cues = await CuesOf(db, current.Id, ct);
        // An empty draft cannot be published, so nothing has to be said about its cues.
        var carried = comparison.To.Count == 0 ? [] : cues.Select(comparison.Carry).ToList();
        var staying = carried.Where(c => c.LostLine is null).ToLookup(c => c.LineId, c => new CueNameResponse(c.Type, c.Number));
        var changes = comparison.Changes().ToList();
        return TypedResults.Ok(new ScriptComparisonResponse(
            ToResponse(current),
            changes.Count(c => c.Before is null), changes.Count(c => c.Before is not null && c.After is not null), changes.Count(c => c.After is null),
            changes.Take(MaxChanges).Select(c => new ScriptChangeResponse(
                ToPreview(c.Before), ToPreview(c.After), c.Before is null || c.After is null ? [] : staying[c.After.Id].ToList())).ToList(),
            cues.Count,
            carried.Where(c => c.LostLine is not null).Select(c => new LostCueResponse(c.Type, c.Number, c.LostLine!)).ToList(),
            BeyondLimit(versions).Select(ToResponse).FirstOrDefault(),
            State(comparison, cues)));
    }

    private static async Task<Results<Ok<ScriptVersionDetailResponse>, NotFound>> GetVersion(
        Guid productionId, Guid versionId, AppDbContext db, CancellationToken ct)
    {
        var version = await db.ScriptVersions.AsNoTracking().SingleOrDefaultAsync(v => v.Id == versionId && v.ProductionId == productionId, ct);
        return version is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new ScriptVersionDetailResponse(ToResponse(version), await Lines(db, versionId, ct)));
    }

    private static Results<Ok<ScriptPreviewResponse>, ProblemHttpResult> Preview(Guid productionId, ImportScriptRequest request)
    {
        var (lines, error, hasOldFont) = ReadScript(request);
        if (error is not null) return TypedResults.Problem(error, statusCode: 400);
        return TypedResults.Ok(new ScriptPreviewResponse(
            lines.Count(l => l.Kind == ScriptLineKind.Act), lines.Count(l => l.Kind == ScriptLineKind.Scene), lines.Count,
            // As found, so the names still match what the person ticks and changes.
            lines.Where(l => l.Speaker is not null).GroupBy(l => l.Speaker!)
                .Select(g => new SpeakerResponse(g.Key, g.Count())).OrderByDescending(s => s.Lines).Take(MaxSpeakers).ToList(),
            lines.Take(PreviewLines).Select(l => new ScriptLinePreview(l.Kind, l.Text, l.Speaker)).ToList(),
            hasOldFont));
    }

    private static async Task<Results<Ok<CreatedScriptResponse>, ProblemHttpResult>> Import(
        Guid productionId, ImportScriptRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (lines, error, _) = ReadScript(request);
        if (error is not null) return TypedResults.Problem(error, statusCode: 400);
        var name = ContactDetails.CleanName(request.Name);

        ProblemHttpResult? problem = null;
        var versionId = Guid.Empty;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var production = await ProductionTitle(db, productionId, ct);
            if (production is null) problem = TypedResults.Problem("This production no longer exists.", statusCode: 404);
            else if (await db.ScriptVersions.AnyAsync(v => v.ProductionId == productionId && v.Status == ScriptVersionStatus.Draft, ct))
                problem = TypedResults.Problem("There is already a draft. Publish or delete it first.", statusCode: 409);
            if (problem is not null) return false;

            var version = new ScriptVersion
            {
                ProductionId = productionId,
                Name = name.Length == 0 ? "Script" : name,
                CreatedAt = DateTimeOffset.UtcNow,
            };
            db.Add(version);
            db.AddRange(lines.Select((line, index) => new ScriptLine
            {
                VersionId = version.Id,
                Position = (index + 1) * Gap,
                Kind = line.Kind,
                Text = line.Text,
                Speaker = line.Speaker,
            }));
            db.Record(user.UserId(), ActivityAction.ScriptImported, productionTitle: production);
            await db.SaveChangesAsync(ct);
            versionId = version.Id;
            return true;
        }, ct);
        return problem is null ? TypedResults.Ok(new CreatedScriptResponse(versionId)) : problem;
    }

    private static async Task<Results<NoContent, NotFound>> DeleteDraft(
        Guid productionId, Guid versionId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var deleted = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var version = await FindEditable(db, productionId, versionId, ct);
            if (version?.Status != ScriptVersionStatus.Draft) return false;
            db.Remove(version);
            db.Record(user.UserId(), ActivityAction.ScriptDraftDeleted, productionTitle: await ProductionTitle(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    /// <param name="reviewed">The state of the comparison the person saw.</param>
    private static async Task<Results<NoContent, ProblemHttpResult>> Publish(
        Guid productionId, Guid versionId, string? reviewed, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            problem = null;
            await db.LockOrganization(ct);
            var versions = await db.ScriptVersions.Where(v => v.ProductionId == productionId).ToListAsync(ct);
            var version = versions.SingleOrDefault(v => v.Id == versionId);
            if (version?.Status != ScriptVersionStatus.Draft)
            {
                problem = TypedResults.Problem("This draft was already published or deleted.", statusCode: 404);
                return false;
            }
            if (!await db.ScriptLines.AnyAsync(l => l.VersionId == versionId, ct))
            {
                problem = TypedResults.Problem("This draft has no lines.", statusCode: 409);
                return false;
            }
            if (versions.SingleOrDefault(v => v.Status == ScriptVersionStatus.Current) is { } current)
            {
                var comparison = await Comparison(db, current.Id, versionId, ct);
                var cues = await CuesOf(db, current.Id, ct);
                if (reviewed is not null && reviewed != State(comparison, cues))
                {
                    problem = TypedResults.Problem(
                        "The draft, the published script or its cues changed since you opened this page. Look at the changes again.", statusCode: 409);
                    return false;
                }
                db.RemoveRange(BeyondLimit(versions));
                current.Status = ScriptVersionStatus.Replaced;
                // Saved first, because the database allows only one current version at any moment.
                await db.SaveChangesAsync(ct);
                await CastingEndpoints.CopySilentParts(db, current.Id, comparison, ct);
                await EventScenes.Follow(db, productionId, comparison, ct);
                // Copies, so the replaced version keeps its own.
                db.AddRange(cues.Select(comparison.Carry));
            }
            version.Status = ScriptVersionStatus.Current;
            version.PublishedAt = DateTimeOffset.UtcNow;
            db.Record(user.UserId(), ActivityAction.ScriptPublished, productionTitle: await ProductionTitle(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>Makes a replaced version the published one again, with the cues and silent parts it had.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> Restore(
        Guid productionId, Guid versionId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var restored = await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var versions = await db.ScriptVersions.Where(v => v.ProductionId == productionId).ToListAsync(ct);
            var version = versions.SingleOrDefault(v => v.Id == versionId);
            if (version?.Status != ScriptVersionStatus.Replaced) return false;
            if (versions.SingleOrDefault(v => v.Status == ScriptVersionStatus.Current) is { } current)
            {
                current.Status = ScriptVersionStatus.Replaced;
                // Saved first, because the database allows only one current version at any moment.
                await db.SaveChangesAsync(ct);
                await EventScenes.Follow(db, productionId, await Comparison(db, current.Id, versionId, ct), ct);
            }
            version.Status = ScriptVersionStatus.Current;
            version.PublishedAt = DateTimeOffset.UtcNow;
            db.Record(user.UserId(), ActivityAction.ScriptRestored, productionTitle: await ProductionTitle(db, productionId, ct));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return restored
            ? TypedResults.NoContent()
            : TypedResults.Problem("This version was deleted, or it is the published one already.", statusCode: 404);
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> RenameSpeaker(
        Guid productionId, Guid versionId, RenameSpeakerRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanSpeaker(request.To, out var name)) return Invalid("to", InvalidSpeaker);
        var problem = await Edit(db, user, productionId, versionId, async () =>
        {
            var lines = await db.ScriptLines.Where(l => l.VersionId == versionId && l.Speaker == request.From).ToListAsync(ct);
            if (lines.Count == 0) return TypedResults.Problem($"Nobody called {request.From} speaks in this script any more.", statusCode: 404);
            foreach (var line in lines) line.Speaker = name;
            if (await db.ScriptVersions.AnyAsync(v => v.Id == versionId && v.Status == ScriptVersionStatus.Current, ct))
            {
                // RAM and Ram are one character. While one of them still speaks, the people stay there.
                var others = await db.ScriptLines.Where(l => l.VersionId == versionId && l.Speaker != null && l.Speaker != request.From)
                    .Select(l => l.Speaker!).Distinct().ToListAsync(ct);
                if (Character.Names.Equals(request.From, name) || !others.Contains(request.From, Character.Names))
                    await CastingEndpoints.FollowRename(db, productionId, request.From, name, ct);
            }
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<Ok<ScriptEditResponse>, ValidationProblem, ProblemHttpResult>> AddLine(
        Guid productionId, Guid versionId, AddScriptLineRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var (texts, speaker, invalid) = Clean(request.Line);
        if (invalid is not null) return invalid;

        ScriptEditResponse? answer = null;
        var problem = await Edit(db, user, productionId, versionId, async () =>
        {
            var after = request.AfterId is { } id ? await FindLine(db, versionId, id, ct) : null;
            if (request.AfterId is not null && after is null) return LineGone();
            if (await IsFull(db, versionId, texts.Count, ct)) return Full();
            var (positions, isRenumbered) = await MakeRoom(db, versionId, after, texts.Count, ct);
            answer = new(Insert(db, versionId, request.Line.Kind, speaker, texts, positions), null, isRenumbered);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(answer) : problem;
    }

    private static async Task<Results<Ok<ScriptEditResponse>, ValidationProblem, ProblemHttpResult>> UpdateLine(
        Guid productionId, Guid versionId, Guid lineId, ScriptLineChangeRequest request, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        var (from, to) = (request.From, request.To);
        var (texts, speaker, invalid) = Clean(to);
        if (invalid is not null) return invalid;

        ScriptEditResponse? answer = null;
        var problem = await Edit(db, user, productionId, versionId, async () =>
        {
            var line = await FindLine(db, versionId, lineId, ct);
            if (line is null) return LineGone();
            // It may have been split or joined, and then this text would double or lose words.
            if (to.Text != from.Text && line.Text != from.Text) return ChangedMeanwhile();
            if (to.Kind != from.Kind) line.Kind = to.Kind;
            if (to.Speaker != from.Speaker || to.Kind != from.Kind) line.Speaker = speaker;
            if (line.Kind == ScriptLineKind.Speech != line.Speaker is not null) return ChangedMeanwhile();

            var (added, isRenumbered) = (new List<ScriptLineResponse>(), false);
            if (to.Text != from.Text)
            {
                line.Text = texts[0];
                if (texts.Count > 1)
                {
                    if (await IsFull(db, versionId, texts.Count - 1, ct)) return Full();
                    (var positions, isRenumbered) = await MakeRoom(db, versionId, line, texts.Count - 1, ct);
                    added = Insert(db, versionId, line.Kind, line.Speaker, texts.Skip(1), positions);
                    await CueEndpoints.FollowSplit(db, line.Id, texts, added, ct);
                }
            }
            answer = new([ToResponse(line), .. added], null, isRenumbered);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(answer) : problem;
    }

    private static async Task<Results<Ok<ScriptEditResponse>, ProblemHttpResult>> DeleteLine(
        Guid productionId, Guid versionId, Guid lineId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await Edit(db, user, productionId, versionId, async () =>
        {
            var line = await FindLine(db, versionId, lineId, ct);
            if (line is null) return LineGone();
            var cues = await db.Cues.Where(c => c.LineId == lineId).Select(c => new { NeedsPlace = c.LostLine != null }).ToListAsync(ct);
            if (cues.Count > 0)
                return TypedResults.Problem(
                    cues.All(c => c.NeedsPlace)
                        ? "Cues that need a place are kept near this line. On the page with the cues, give them one or delete them first."
                        : "This line has cues. Move or delete them first.",
                    statusCode: 409);
            db.Remove(line);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(new ScriptEditResponse([], lineId, false)) : problem;
    }

    /// <summary>Adds the text of the next line to this one.</summary>
    private static async Task<Results<Ok<ScriptEditResponse>, ProblemHttpResult>> JoinNext(
        Guid productionId, Guid versionId, Guid lineId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        ScriptEditResponse? answer = null;
        var problem = await Edit(db, user, productionId, versionId, async () =>
        {
            var line = await FindLine(db, versionId, lineId, ct);
            if (line is null) return LineGone();
            var next = await db.ScriptLines.Where(l => l.VersionId == versionId && l.Position > line.Position)
                .OrderBy(l => l.Position).FirstOrDefaultAsync(ct);
            if (next is null) return TypedResults.Problem("There is no line after this one.", statusCode: 409);
            if (next.Kind != line.Kind || next.Speaker != line.Speaker)
                return TypedResults.Problem("Only lines of the same kind and speaker can be joined.", statusCode: 409);
            var text = $"{line.Text} {next.Text}";
            if (text.Length > ScriptLine.TextMaxLength) return TypedResults.Problem("Together these lines are too long.", statusCode: 409);
            // Where the two meet, a cue would end up in the middle of the line.
            if (await db.Cues.AnyAsync(
                c => c.LostLine == null && (c.LineId == next.Id || (c.LineId == lineId && c.Place == CuePlace.After)), ct))
                return TypedResults.Problem("There are cues between these lines. Move or delete them first.", statusCode: 409);
            line.Text = text;
            // Moved before the delete, which would take them with it.
            var present = db.SilentParts.Where(s => s.LineId == line.Id);
            await db.SilentParts.Where(s => s.LineId == next.Id && !present.Any(p => p.CharacterId == s.CharacterId))
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.LineId, line.Id), ct);
            // Only cues that need a place are left there, and they just wait near it.
            await db.Cues.Where(c => c.LineId == next.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.LineId, line.Id), ct);
            var chosen = db.EventScenes.Where(s => s.LineId == line.Id);
            await db.EventScenes.Where(s => s.LineId == next.Id && !chosen.Any(c => c.EventId == s.EventId))
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.LineId, line.Id), ct);
            db.Remove(next);
            answer = new([ToResponse(line)], next.Id, false);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(answer) : problem;
    }

    /// <summary>Runs a correction, and records it when it changes what every member reads.</summary>
    private static async Task<ProblemHttpResult?> Edit(
        AppDbContext db, ClaimsPrincipal user, Guid productionId, Guid versionId, Func<Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var version = await FindEditable(db, productionId, versionId, ct);
            problem = version is null ? TypedResults.Problem("This version was replaced or deleted.", statusCode: 404) : await work();
            if (problem is not null) return false;
            if (version!.Status == ScriptVersionStatus.Current && db.ChangeTracker.HasChanges())
                await db.RecordOncePerHour(user.UserId(), ActivityAction.ScriptCorrected, await ProductionTitle(db, productionId, ct), ct);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem;
    }

    private static (IReadOnlyList<ReadLine> Lines, string? Error, bool HasOldHindiFont) ReadScript(ImportScriptRequest request)
    {
        var (lines, error, hasOldFont) = ScriptReader.Read(request.Name, request.Text, request.NotNames);
        if (error is not null || request.Renames.Count == 0) return (lines, error, hasOldFont);

        var names = new Dictionary<string, string>();
        foreach (var rename in request.Renames)
        {
            if (!TryCleanSpeaker(rename.To, out var name)) return ([], InvalidSpeaker, false);
            names[rename.From] = name;
        }
        return (lines.Select(l => l.Speaker is not null && names.TryGetValue(l.Speaker, out var name) ? l with { Speaker = name } : l).ToList(),
            null, hasOldFont);
    }

    private static List<ScriptLineResponse> Insert(
        AppDbContext db, Guid versionId, ScriptLineKind kind, string? speaker, IEnumerable<string> texts, List<int> positions)
    {
        var lines = texts.Zip(positions, (text, position) =>
            new ScriptLine { VersionId = versionId, Position = position, Kind = kind, Text = text, Speaker = speaker }).ToList();
        db.AddRange(lines);
        return lines.Select(ToResponse).ToList();
    }

    /// <summary>Free positions after a line, or before the first one. Spreads all lines out again when the gap is used up.</summary>
    private static async Task<(List<int> Positions, bool IsRenumbered)> MakeRoom(
        AppDbContext db, Guid versionId, ScriptLine? after, int count, CancellationToken ct)
    {
        var start = after?.Position ?? 0;
        var next = await db.ScriptLines.Where(l => l.VersionId == versionId && l.Position > start)
            .OrderBy(l => l.Position).Select(l => (int?)l.Position).FirstOrDefaultAsync(ct);
        var step = Math.Min(Gap, ((next ?? int.MaxValue) - start) / (count + 1));
        if (step > 0) return (Enumerable.Range(1, count).Select(i => start + i * step).ToList(), false);

        var lines = await db.ScriptLines.Where(l => l.VersionId == versionId).OrderBy(l => l.Position).ToListAsync(ct);
        var positions = new List<int>();
        var position = 0;
        if (after is null) Reserve();
        foreach (var line in lines)
        {
            line.Position = position += Gap;
            if (line == after) Reserve();
        }
        return (positions, true);

        void Reserve()
        {
            for (var i = 0; i < count; i++) positions.Add(position += Gap);
        }
    }

    private static async Task<bool> IsFull(AppDbContext db, Guid versionId, int added, CancellationToken ct) =>
        await db.ScriptLines.CountAsync(l => l.VersionId == versionId, ct) + added > ScriptReader.MaxLines;

    /// <param name="versions">All of a production, with the draft that is about to be published.</param>
    private static IEnumerable<ScriptVersion> BeyondLimit(List<ScriptVersion> versions) =>
        versions.Where(v => v.Status == ScriptVersionStatus.Replaced).OrderBy(v => v.PublishedAt).Take(versions.Count - MaxVersions).ToList();

    internal static async Task<ScriptComparison> Comparison(AppDbContext db, Guid fromVersion, Guid toVersion, CancellationToken ct)
    {
        return new(await InOrder(fromVersion), await InOrder(toVersion));

        Task<List<ScriptLine>> InOrder(Guid versionId) =>
            db.ScriptLines.AsNoTracking().Where(l => l.VersionId == versionId).OrderBy(l => l.Position).ToListAsync(ct);
    }

    private static Task<List<Cue>> CuesOf(AppDbContext db, Guid versionId, CancellationToken ct) =>
        db.Cues.AsNoTracking().Where(c => c.VersionId == versionId).OrderBy(c => c.Type).ThenBy(c => c.Number).ToListAsync(ct);

    /// <summary>Differs as soon as a line of either version or a cue does.</summary>
    private static string State(ScriptComparison comparison, List<Cue> cues) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { comparison.From, comparison.To, cues })));

    private static Task<ScriptVersion?> FindEditable(AppDbContext db, Guid productionId, Guid versionId, CancellationToken ct) =>
        db.ScriptVersions.SingleOrDefaultAsync(
            v => v.Id == versionId && v.ProductionId == productionId && v.Status != ScriptVersionStatus.Replaced, ct);

    private static Task<ScriptLine?> FindLine(AppDbContext db, Guid versionId, Guid lineId, CancellationToken ct) =>
        db.ScriptLines.SingleOrDefaultAsync(l => l.Id == lineId && l.VersionId == versionId, ct);

    private static Task<string?> ProductionTitle(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);

    private static Task<List<ScriptLineResponse>> Lines(AppDbContext db, Guid versionId, CancellationToken ct) =>
        db.ScriptLines.Where(l => l.VersionId == versionId).OrderBy(l => l.Position)
            .Select(l => new ScriptLineResponse(l.Id, l.Position, l.Kind, l.Text, l.Speaker)).ToListAsync(ct);

    private static ScriptVersionResponse ToResponse(ScriptVersion v) => new(v.Id, v.Name, v.Status, v.CreatedAt, v.PublishedAt);

    private static ScriptLineResponse ToResponse(ScriptLine l) => new(l.Id, l.Position, l.Kind, l.Text, l.Speaker);

    private static ScriptLinePreview? ToPreview(ScriptLine? l) => l is null ? null : new(l.Kind, l.Text, l.Speaker);

    private static (List<string> Texts, string? Speaker, ValidationProblem? Invalid) Clean(ScriptLineRequest line)
    {
        var texts = line.Text.ReplaceLineEndings("\n").Split('\n').Select(ContactDetails.CleanName).Where(t => t.Length > 0).ToList();
        if (texts.Count == 0) return ([], null, Invalid("text", "Enter the text. To remove a line, delete it."));
        if (texts.Any(t => t.Length > ScriptLine.TextMaxLength))
            return ([], null, Invalid("text", $"A line can have up to {ScriptLine.TextMaxLength} characters."));
        if (line.Kind != ScriptLineKind.Speech) return (texts, null, null);
        return TryCleanSpeaker(line.Speaker ?? "", out var speaker) ? (texts, speaker, null) : ([], null, Invalid("speaker", InvalidSpeaker));
    }

    private static bool TryCleanSpeaker(string input, out string name)
    {
        name = SpeakerName.Clean(input);
        return name.Length is > 0 and <= ScriptLine.SpeakerMaxLength;
    }

    private static readonly string InvalidSpeaker = $"Enter a speaker's name of up to {ScriptLine.SpeakerMaxLength} characters.";

    private static ProblemHttpResult LineGone() => TypedResults.Problem("This line no longer exists.", statusCode: 404);

    private static ProblemHttpResult ChangedMeanwhile() =>
        TypedResults.Problem("Someone else changed this line. Close it and look again.", statusCode: 409);

    private static ProblemHttpResult Full() => TypedResults.Problem($"A script can have up to {ScriptReader.MaxLines} lines.", statusCode: 409);

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
