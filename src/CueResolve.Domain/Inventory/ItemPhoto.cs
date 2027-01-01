using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Inventory;

/// <summary>An item's picture, in its own table so that lists never load it. A new picture is a new row, so browsers can keep the old one.</summary>
public class ItemPhoto : ITenantOwned
{
    public const int ImageMaxBytes = 150_000;
    public const int ThumbnailMaxBytes = 20_000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ItemId { get; init; }
    public required byte[] Image { get; init; }
    public required byte[] Thumbnail { get; init; }

    /// <summary>Whether it starts and ends like a JPEG, so nothing else is stored under that name.</summary>
    public static bool IsJpeg(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 4 && bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) && bytes.EndsWith((ReadOnlySpan<byte>)[0xFF, 0xD9]);
}
