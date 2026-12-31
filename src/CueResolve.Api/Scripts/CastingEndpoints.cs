using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Scripts;

/// <summary>Every member can read this, so it must never hold contact details beyond the name.</summary>
/// <param name="ContactId">Null for members who do not manage the casting.</param>
public record CastPersonResponse(string Name, CastingPart Part, bool IsYou, Guid? ContactId);

/// <param name="Id">Null while nothing is stored about someone who speaks in the script.</param>
/// <param name="Lines">How many lines they speak. Someone who speaks can only be renamed or removed in the script.</param>
public record CharacterResponse(Guid? Id, string Name, int Lines, IReadOnlyList<CastPersonResponse> People);

/// <summary>One person who plays several characters in one scene.</summary>
public record CastClashResponse(string Person, IReadOnlyList<string> Characters);

/// <param name="Id">The heading's line. Null for what comes before the first heading.</param>
public record PlaySceneResponse(
    Guid? Id, string? Act, string? Title, IReadOnlyList<string> Speaking, IReadOnlyList<string> Silent,
    IReadOnlyList<CastClashResponse> Clashes);

/// <param name="HasScript">Whether one is published. Characters can be cast before that.</param>
public record CastingResponse(bool HasScript, IReadOnlyList<CharacterResponse> Characters, IReadOnlyList<PlaySceneResponse> Scenes);

/// <param name="Part">Null takes the person off the character.</param>
public record CastingChange(Guid ContactId, CastingPart? Part);

/// <summary>Holds only what the person changed, so it cannot undo what someone else changed meanwhile.</summary>
public record CastCharacterRequest([Required] string Name, [MaxLength(CastingEndpoints.MaxPeople)] IReadOnlyList<CastingChange> Changes);

public record CharacterRequest([Required] string Name);

/// <summary>Names of characters. Holds only what the person changed.</summary>
public record SilentPartsRequest(
    [MaxLength(CastingEndpoints.MaxCharacters)] IReadOnlyList<string> Added,
    [MaxLength(CastingEndpoints.MaxCharacters)] IReadOnlyList<string> Removed);

public static class CastingEndpoints
{
    public const int MaxCharacters = 500;
    /// <summary>For one character.</summary>
    public const int MaxPeople = 20;

    public static void MapCastingEndpoints(this IEndpointRouteBuilder productions)
    {
        var casting = productions.MapGroup("/{productionId:guid}/casting");
        casting.MapGet("", Get).WithName("GetCasting");

        var managed = casting.MapGroup("").RequireAuthorization(OrganizationPolicies.ManageScripts);
        managed.MapPut("", Cast).WithName("CastCharacter")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPost("/characters", Add).WithName("AddCharacter")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/characters/{characterId:guid}", Rename).WithName("RenameCharacter")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/characters/{characterId:guid}", Delete).WithName("DeleteCharacter")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapPut("/scenes/{lineId:guid}", SetSilent).WithName("SetSilentParts")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<CastingResponse>, NotFound>> Get(
        Guid productionId, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!await db.Productions.AnyAsync(p => p.Id == productionId, ct)) return TypedResults.NotFound();
        var showIds = tenant.Role?.CanManageScripts() == true;
        var userId = user.UserId();
        var versionId = await CurrentVersion(db, productionId, ct);
        var lines = versionId is { } id ? await SceneLines(db, id, ct) : [];
        var stored = await db.Characters.AsNoTracking().Where(c => c.ProductionId == productionId).ToListAsync(ct);
        var ids = db.Characters.Where(c => c.ProductionId == productionId).Select(c => c.Id);
        var people = (await db.Castings.Where(c => ids.Contains(c.CharacterId))
            .Join(db.Contacts, c => c.ContactId, c => c.Id, (casting, contact) => new
            {
                casting.CharacterId,
                casting.ContactId,
                casting.Part,
                contact.Name,
                IsYou = contact.UserId == userId,
            })
            .ToListAsync(ct)).ToLookup(p => p.CharacterId);
        var silent = (await db.SilentParts.Where(s => ids.Contains(s.CharacterId)).ToListAsync(ct)).ToLookup(s => s.LineId, s => s.CharacterId);

        var spoken = lines.Where(l => l.Speaker is not null).GroupBy(l => l.Speaker!, Character.Names)
            .ToDictionary(g => g.Key, g => g.Count(), Character.Names);
        var storedByName = stored.ToDictionary(c => c.Name, Character.Names);
        // The script's spelling wins, because that is what people read.
        var names = spoken.Keys.Concat(stored.Select(c => c.Name)).Distinct(Character.Names).ToDictionary(n => n, Character.Names);
        var characters = names.Values
            .Select(name =>
            {
                var character = storedByName.GetValueOrDefault(name);
                var cast = character is null ? [] : people[character.Id].OrderBy(p => p.Part).ThenBy(p => p.Name)
                    .Select(p => new CastPersonResponse(p.Name, p.Part, p.IsYou, showIds ? p.ContactId : null)).ToList();
                return new CharacterResponse(character?.Id, name, spoken.GetValueOrDefault(name), cast);
            })
            .OrderByDescending(c => c.Lines).ThenBy(c => c.Name).ToList();

        var scenes = PlayScenes.Read(lines).Select(scene =>
        {
            var speaking = scene.Speakers.Select(name => names[name]).ToList();
            var present = scene.HeadingId is { } heading ? silent[heading].ToHashSet() : [];
            var others = stored.Where(c => present.Contains(c.Id)).Select(c => names[c.Name])
                .Except(speaking).Order().ToList();
            var clashes = speaking.Concat(others)
                .SelectMany(name => storedByName.TryGetValue(name, out var character)
                    ? people[character.Id].Where(p => p.Part == CastingPart.Main).Select(p => (p.ContactId, Person: p.Name, Character: name))
                    : [])
                .GroupBy(p => p.ContactId).Where(g => g.Count() > 1)
                .Select(g => new CastClashResponse(g.First().Person, g.Select(p => p.Character).ToList()))
                .OrderBy(c => c.Person).ToList();
            return new PlaySceneResponse(scene.HeadingId, scene.Act, scene.Title, speaking, others, clashes);
        }).ToList();
        return TypedResults.Ok(new CastingResponse(versionId is not null, characters, scenes));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Cast(
        Guid productionId, CastCharacterRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        await Edit(db, productionId, async production =>
        {
            var (character, problem) = await FindOrAdd(db, productionId, request.Name, ct);
            if (character is null) return problem;
            var castings = await db.Castings.Where(c => c.CharacterId == character.Id).ToListAsync(ct);
            foreach (var (contactId, part) in request.Changes)
            {
                var casting = castings.SingleOrDefault(c => c.ContactId == contactId);
                if (casting?.Part == part) continue;
                var name = await db.Contacts.Where(c => c.Id == contactId).Select(c => c.Name).SingleOrDefaultAsync(ct);
                if (name is null) return Problem("This contact no longer exists.", 404);
                if (part is null)
                {
                    db.Remove(casting!);
                    castings.Remove(casting!);
                }
                else if (casting is not null) casting.Part = part.Value;
                else
                {
                    if (!await db.ProductionMembers.AnyAsync(m => m.ProductionId == productionId && m.ContactId == contactId, ct))
                        return Problem($"{name} is not in the team of this production.", 409);
                    casting = new Casting { CharacterId = character.Id, ContactId = contactId, Part = part.Value };
                    db.Add(casting);
                    castings.Add(casting);
                }
                db.Record(user.UserId(), part is null ? ActivityAction.PersonUncast : ActivityAction.PersonCast, name, productionTitle: production);
            }
            return castings.Count > MaxPeople ? Problem($"A character can have up to {MaxPeople} people.", 409) : null;
        }, ct);

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Add(
        Guid productionId, CharacterRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanName(request.Name, out var name)) return InvalidName();
        var problem = await EditOrProblem(db, productionId, async production =>
        {
            if (await IsTaken(db, productionId, name, ct)) return AlreadyThere(name);
            if (await IsFull(db, productionId, ct)) return Full();
            db.Add(new Character { ProductionId = productionId, Name = name });
            await db.RecordOncePerHour(user.UserId(), ActivityAction.CastingChanged, production, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <summary>For someone who does not speak, such as when a new version calls them something else.</summary>
    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Rename(
        Guid productionId, Guid characterId, CharacterRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!TryCleanName(request.Name, out var name)) return InvalidName();
        var problem = await EditOrProblem(db, productionId, async production =>
        {
            var (character, problem) = await FindUnspoken(db, productionId, characterId, ct);
            if (character is null) return problem;
            // A speaker about whom nothing is stored yet can be taken over. That is how a casting moves to a new name.
            var stored = await Stored(db, productionId, ct);
            if (stored.Any(c => c.Id != characterId && Character.Names.Equals(c.Name, name))) return AlreadyThere(name);
            if (character.Name == name) return null;
            character.Name = name;
            await db.RecordOncePerHour(user.UserId(), ActivityAction.CastingChanged, production, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(
        Guid productionId, Guid characterId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        await Edit(db, productionId, async production =>
        {
            var (character, problem) = await FindUnspoken(db, productionId, characterId, ct);
            if (character is null) return problem;
            db.Remove(character); // Who plays them goes with it.
            await db.RecordOncePerHour(user.UserId(), ActivityAction.CastingChanged, production, ct);
            return null;
        }, ct);

    private static async Task<Results<NoContent, ProblemHttpResult>> SetSilent(
        Guid productionId, Guid lineId, SilentPartsRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        await Edit(db, productionId, async production =>
        {
            var versionId = await CurrentVersion(db, productionId, ct);
            if (!await db.ScriptLines.AnyAsync(l => l.Id == lineId && l.VersionId == versionId
                    && (l.Kind == ScriptLineKind.Act || l.Kind == ScriptLineKind.Scene), ct))
                return Problem("This scene is no longer in the script.", 404);
            var present = await db.SilentParts.Where(s => s.LineId == lineId).ToListAsync(ct);
            var removed = (await Stored(db, productionId, ct)).Where(c => request.Removed.Contains(c.Name, Character.Names))
                .Select(c => c.Id).ToHashSet();
            db.RemoveRange(present.Where(s => removed.Contains(s.CharacterId)));
            foreach (var name in request.Added.Distinct(Character.Names))
            {
                var (character, problem) = await FindOrAdd(db, productionId, name, ct);
                if (character is null) return problem;
                if (present.All(s => s.CharacterId != character.Id)) db.Add(new SilentPart { CharacterId = character.Id, LineId = lineId });
            }
            if (db.ChangeTracker.HasChanges())
                await db.RecordOncePerHour(user.UserId(), ActivityAction.CastingChanged, production, ct);
            return null;
        }, ct);

    /// <summary>Called when a speaker of the published script gets another name, so their people stay with them.</summary>
    public static async Task FollowRename(AppDbContext db, Guid productionId, string from, string to, CancellationToken ct)
    {
        var stored = await Stored(db, productionId, ct);
        var character = stored.SingleOrDefault(c => Character.Names.Equals(c.Name, from));
        if (character is null) return;
        var other = stored.SingleOrDefault(c => c != character && Character.Names.Equals(c.Name, to));
        if (other is null)
        {
            character.Name = to;
            return;
        }

        // The two become one. Who plays both keeps the bigger part.
        var castings = await db.Castings.Where(c => c.CharacterId == character.Id || c.CharacterId == other.Id).ToListAsync(ct);
        foreach (var moved in castings.Where(c => c.CharacterId == character.Id).ToList())
        {
            var same = castings.SingleOrDefault(c => c.CharacterId == other.Id && c.ContactId == moved.ContactId);
            if (same is null) moved.CharacterId = other.Id;
            else if (moved.Part == CastingPart.Main) same.Part = CastingPart.Main;
        }
        var parts = await db.SilentParts.Where(s => s.CharacterId == character.Id || s.CharacterId == other.Id).ToListAsync(ct);
        var present = parts.Where(s => s.CharacterId == other.Id).Select(s => s.LineId).ToHashSet();
        foreach (var moved in parts.Where(s => s.CharacterId == character.Id && !present.Contains(s.LineId))) moved.CharacterId = other.Id;
        // Saved first, or deleting the character would take what was moved with it.
        await db.SaveChangesAsync(ct);
        db.Remove(character);
    }

    /// <summary>Gives a new version the silent parts of the one it replaces, in the scenes with the same heading.</summary>
    public static async Task CopySilentParts(AppDbContext db, Guid fromVersion, Guid toVersion, CancellationToken ct)
    {
        var from = await SceneLines(db, fromVersion, ct);
        var headings = db.ScriptLines.Where(l => l.VersionId == fromVersion).Select(l => l.Id);
        var parts = await db.SilentParts.Where(s => headings.Contains(s.LineId)).ToListAsync(ct);
        if (parts.Count == 0) return;
        var matches = PlayScenes.Match(PlayScenes.Read(from), PlayScenes.Read(await SceneLines(db, toVersion, ct)));
        foreach (var part in parts)
            if (matches.TryGetValue(part.LineId, out var lineId)) db.Add(new SilentPart { CharacterId = part.CharacterId, LineId = lineId });
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Edit(
        AppDbContext db, Guid productionId, Func<string, Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        var problem = await EditOrProblem(db, productionId, work, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }

    /// <param name="work">Gets the production's title.</param>
    private static async Task<ProblemHttpResult?> EditOrProblem(
        AppDbContext db, Guid productionId, Func<string, Task<ProblemHttpResult?>> work, CancellationToken ct)
    {
        ProblemHttpResult? problem = null;
        await db.InTransaction(async () =>
        {
            await db.LockOrganization(ct);
            var production = await db.Productions.Where(p => p.Id == productionId).Select(p => p.Title).SingleOrDefaultAsync(ct);
            problem = production is null ? Problem("This production no longer exists.", 404) : await work(production);
            if (problem is not null) return false;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return problem;
    }

    private static async Task<(Character? Character, ProblemHttpResult? Problem)> FindOrAdd(
        AppDbContext db, Guid productionId, string name, CancellationToken ct)
    {
        var character = (await Stored(db, productionId, ct)).SingleOrDefault(c => Character.Names.Equals(c.Name, name));
        if (character is not null) return (character, null);
        var speaker = (await Speakers(db, productionId, ct)).FirstOrDefault(s => Character.Names.Equals(s, name));
        if (speaker is null) return (null, Problem($"There is no character called {name} any more.", 404));
        if (await IsFull(db, productionId, ct)) return (null, Full());
        character = new Character { ProductionId = productionId, Name = speaker };
        db.Add(character);
        return (character, null);
    }

    private static async Task<(Character? Character, ProblemHttpResult? Problem)> FindUnspoken(
        AppDbContext db, Guid productionId, Guid characterId, CancellationToken ct)
    {
        var character = await db.Characters.SingleOrDefaultAsync(c => c.Id == characterId && c.ProductionId == productionId, ct);
        if (character is null) return (null, Problem("This character no longer exists.", 404));
        return (await Speakers(db, productionId, ct)).Contains(character.Name, Character.Names)
            ? (null, Problem($"{character.Name} speaks in the script. Change the name there.", 409))
            : (character, null);
    }

    /// <summary>Compared in memory, because the database compares capitals its own way.</summary>
    private static Task<List<Character>> Stored(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.Characters.Where(c => c.ProductionId == productionId).ToListAsync(ct);

    private static async Task<bool> IsTaken(AppDbContext db, Guid productionId, string name, CancellationToken ct) =>
        (await Stored(db, productionId, ct)).Any(c => Character.Names.Equals(c.Name, name))
        || (await Speakers(db, productionId, ct)).Contains(name, Character.Names);

    private static async Task<bool> IsFull(AppDbContext db, Guid productionId, CancellationToken ct) =>
        await db.Characters.CountAsync(c => c.ProductionId == productionId, ct)
            + db.ChangeTracker.Entries<Character>().Count(e => e.State == EntityState.Added) >= MaxCharacters;

    private static async Task<List<string>> Speakers(AppDbContext db, Guid productionId, CancellationToken ct)
    {
        var versionId = await CurrentVersion(db, productionId, ct);
        return await db.ScriptLines.Where(l => l.VersionId == versionId && l.Speaker != null).Select(l => l.Speaker!).Distinct().ToListAsync(ct);
    }

    private static Task<Guid?> CurrentVersion(AppDbContext db, Guid productionId, CancellationToken ct) =>
        db.ScriptVersions.Where(v => v.ProductionId == productionId && v.Status == ScriptVersionStatus.Current)
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);

    /// <summary>Headings and who speaks. What they say is left out, because it is most of a script.</summary>
    private static async Task<List<ScriptLine>> SceneLines(AppDbContext db, Guid versionId, CancellationToken ct) =>
        (await db.ScriptLines.Where(l => l.VersionId == versionId && l.Kind != ScriptLineKind.Direction).OrderBy(l => l.Position)
            .Select(l => new { l.Id, l.Position, l.Kind, Text = l.Kind == ScriptLineKind.Speech ? "" : l.Text, l.Speaker })
            .ToListAsync(ct))
        .Select(l => new ScriptLine { Id = l.Id, VersionId = versionId, Position = l.Position, Kind = l.Kind, Text = l.Text, Speaker = l.Speaker })
        .ToList();

    private static bool TryCleanName(string input, out string name)
    {
        name = SpeakerName.Clean(input);
        return name.Length is > 0 and <= ScriptLine.SpeakerMaxLength;
    }

    private static ValidationProblem InvalidName() => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        ["name"] = [$"Enter a name of up to {ScriptLine.SpeakerMaxLength} characters."],
    });

    private static ProblemHttpResult AlreadyThere(string name) => Problem($"There already is a character called {name}.", 409);

    private static ProblemHttpResult Full() => Problem($"A production can have up to {MaxCharacters} characters.", 409);

    private static ProblemHttpResult Problem(string message, int status) => TypedResults.Problem(message, statusCode: status);
}
