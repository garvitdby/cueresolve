using Microsoft.AspNetCore.Http.HttpResults;

namespace CueResolve.Api;

/// <summary>For edits that send what each field said when they began, so that two people do not undo each other.</summary>
public static class StaleEdits
{
    /// <summary>Whether a changed field was changed by someone else too. Both may have made the same change.</summary>
    public static bool IsStale<T>(T from, T to, T saved) =>
        !Equals(from, to) && !Equals(from, saved) && !Equals(to, saved);

    public static ProblemHttpResult Stale() =>
        TypedResults.Problem("Someone else changed this meanwhile. Look at it again, then save.", statusCode: 409);
}
