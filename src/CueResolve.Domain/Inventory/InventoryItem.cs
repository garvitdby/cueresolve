using System.Security.Cryptography;
using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Inventory;

// Stored by name in the database, so renaming a value needs a data migration.
public enum ItemCategory
{
    Prop,
    Costume,
    Set,
    Furniture,
    Lights,
    Sound,
    Other,
}

// Stored by name in the database, so renaming a value needs a data migration.
public enum ItemCondition
{
    Good,
    Worn,
    NeedsRepair,
    Unusable,
}

/// <summary>A thing the group owns, or several identical ones. Every member can read it.</summary>
public class InventoryItem : ITenantOwned
{
    public const int NameMaxLength = 120;
    public const int SizeMaxLength = 60;
    public const int PlaceMaxLength = 100;
    public const int NoteMaxLength = 2000;
    public const int MaxCount = 9999;
    public const int CodeLength = 4;
    // No vowels, so a code never spells a word, and nothing that looks like something else on a label.
    private const string CodeLetters = "23456789BCDFGHJKMNPQRTVWXY";

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    /// <summary>What the label says for typing. Unique in the organization, and never changed.</summary>
    public required string Code { get; init; }
    public required string Name { get; set; }
    public ItemCategory Category { get; set; }
    public int Count { get; set; } = 1;
    public string? Size { get; set; }
    public ItemCondition Condition { get; set; }
    /// <summary>Where it is kept.</summary>
    public string? Place { get; set; }
    public string? Note { get; set; }
    /// <summary>No longer used, but kept for its history.</summary>
    public bool IsRetired { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    /// <param name="taken">The organization's codes. The new one is added to them.</param>
    public static string NewCode(HashSet<string> taken)
    {
        string code;
        do code = RandomNumberGenerator.GetString(CodeLetters, CodeLength);
        while (!taken.Add(code));
        return code;
    }
}
