namespace CueResolve.Domain.Inventory;

/// <summary>Pieces of one item that are out or reserved for a while.</summary>
/// <param name="To">The last day, included. Null when nobody knows.</param>
public record Claim(Guid Id, Guid? ProductionId, bool IsLoan, int Count, DateOnly From, DateOnly? To)
{
    /// <summary>The claims that, together with a new one, need more pieces than there are. Empty when there are enough.</summary>
    public static IReadOnlyList<Claim> Shortage(int owned, Claim wanted, IReadOnlyCollection<Claim> others)
    {
        // The need only grows on a day when something begins, so no other days have to be looked at.
        var days = others.Select(o => o.From).Where(wanted.Covers).Append(wanted.From).Distinct();
        var found = new HashSet<Claim>();
        foreach (var day in days)
        {
            var active = others.Where(o => o.Covers(day)).ToList();
            var needed = Needed([.. active, wanted]);
            if (needed > owned && needed > Needed(active)) found.UnionWith(active.Where(o => !o.IsSameUse(wanted)));
        }
        return [.. found.OrderBy(c => c.From).ThenBy(c => c.Id)];
    }

    private bool Covers(DateOnly day) => From <= day && (To is null || day <= To);

    /// <summary>A production taking what it has reserved.</summary>
    private bool IsSameUse(Claim other) => ProductionId is not null && ProductionId == other.ProductionId && IsLoan != other.IsLoan;

    private static int Needed(IReadOnlyCollection<Claim> claims) =>
        claims.Where(c => c.ProductionId is null).Sum(c => c.Count)
        + claims.Where(c => c.ProductionId is not null).GroupBy(c => c.ProductionId)
            .Sum(g => Math.Max(g.Where(c => c.IsLoan).Sum(c => c.Count), g.Where(c => !c.IsLoan).Sum(c => c.Count)));
}
