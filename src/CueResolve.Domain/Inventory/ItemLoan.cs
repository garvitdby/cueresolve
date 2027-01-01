using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Inventory;

/// <summary>
/// Pieces of an item that went out together. When only some come back, those become an entry of their own,
/// so every entry is either out or closed as a whole.
/// </summary>
public class ItemLoan : ITenantOwned
{
    public const int NoteMaxLength = 500;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ItemId { get; init; }
    public required int Count { get; set; }
    /// <summary>Lent to a production, a person or both. Each is null again once it is deleted, which waits until nothing is out.</summary>
    public Guid? ProductionId { get; init; }
    public Guid? ContactId { get; init; }
    public DateTimeOffset LentAt { get; init; }
    public DateOnly? DueOn { get; init; }
    public ItemCondition ConditionOut { get; init; }
    public string? NoteOut { get; init; }
    /// <summary>When it came back or was written off. Null while it is out.</summary>
    public DateTimeOffset? ClosedAt { get; set; }
    /// <summary>Lost or broken, so it will not come back.</summary>
    public bool IsLost { get; set; }
    public ItemCondition? ConditionBack { get; set; }
    public string? NoteBack { get; set; }

    /// <summary>Closes some of the pieces, or all.</summary>
    /// <param name="condition">Null for lost ones.</param>
    /// <returns>The new entry for them, or null when they were all that was out and this one is closed.</returns>
    public ItemLoan? Close(int count, ItemCondition? condition, string? note, DateTimeOffset now)
    {
        if (ClosedAt is not null || count < 1 || count > Count) throw new InvalidOperationException("Not that many are out.");
        ItemLoan? part = null;
        if (count < Count)
        {
            Count -= count;
            part = new ItemLoan
            {
                ItemId = ItemId,
                Count = count,
                ProductionId = ProductionId,
                ContactId = ContactId,
                LentAt = LentAt,
                DueOn = DueOn,
                ConditionOut = ConditionOut,
                NoteOut = NoteOut,
            };
        }
        var closed = part ?? this;
        (closed.ClosedAt, closed.IsLost, closed.ConditionBack, closed.NoteBack) = (now, condition is null, condition, note);
        return part;
    }
}
