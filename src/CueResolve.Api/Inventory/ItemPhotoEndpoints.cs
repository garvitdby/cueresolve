using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Organizations;
using CueResolve.Api.Security;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Inventory;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Inventory;

/// <summary>Two JPEGs in base64. The browser makes them small, which also leaves out where the photo was taken.</summary>
public record ItemPhotoRequest(byte[] Image, byte[] Thumbnail);

public record ItemPhotoResponse(Guid PhotoId);

public static class ItemPhotoEndpoints
{
    /// <summary>About 55 MB of the free database.</summary>
    public const int MaxPhotos = 500;
    private const int MaxRequestBytes = 300_000;

    public static void MapItemPhotoEndpoints(this IEndpointRouteBuilder items, IEndpointRouteBuilder managed)
    {
        var photos = items.MapGroup("/photos/{photoId:guid}").WithMetadata(new RateLimits.Photos());
        photos.MapGet("", Image).WithName("GetItemPhoto");
        photos.MapGet("/thumbnail", Thumbnail).WithName("GetItemThumbnail");
        managed.MapPut("/{itemId:guid}/photo", Set).WithName("SetItemPhoto").WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        managed.MapDelete("/{itemId:guid}/photo", Remove).WithName("RemoveItemPhoto").ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static Task<Results<FileContentHttpResult, NotFound>> Image(Guid photoId, HttpResponse response, AppDbContext db, CancellationToken ct) =>
        Send(db.ItemPhotos.Where(p => p.Id == photoId).Select(p => p.Image), response, ct);

    private static Task<Results<FileContentHttpResult, NotFound>> Thumbnail(Guid photoId, HttpResponse response, AppDbContext db, CancellationToken ct) =>
        Send(db.ItemPhotos.Where(p => p.Id == photoId).Select(p => p.Thumbnail), response, ct);

    private static async Task<Results<FileContentHttpResult, NotFound>> Send(IQueryable<byte[]> query, HttpResponse response, CancellationToken ct)
    {
        if (await query.SingleOrDefaultAsync(ct) is not { } bytes) return TypedResults.NotFound();
        // An address never shows another picture, so the browser can keep it. Shared caches must not.
        response.Headers.CacheControl = "private, max-age=2592000, immutable";
        response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(bytes, "image/jpeg");
    }

    private static async Task<Results<Ok<ItemPhotoResponse>, ProblemHttpResult>> Set(
        Guid itemId, ItemPhotoRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!ItemPhoto.IsJpeg(request.Image) || !ItemPhoto.IsJpeg(request.Thumbnail))
            return TypedResults.Problem("This is not a photo that can be used.", statusCode: 400);
        if (request.Image.Length > ItemPhoto.ImageMaxBytes || request.Thumbnail.Length > ItemPhoto.ThumbnailMaxBytes)
            return TypedResults.Problem("This photo is too large.", statusCode: 400);

        var photo = new ItemPhoto { ItemId = itemId, Image = request.Image, Thumbnail = request.Thumbnail };
        var problem = await ItemEndpoints.Change(db, itemId, async _ =>
        {
            await db.ItemPhotos.Where(p => p.ItemId == itemId).ExecuteDeleteAsync(ct);
            if (await db.ItemPhotos.CountAsync(ct) >= MaxPhotos)
                return TypedResults.Problem($"An organization can have up to {MaxPhotos} photos. Remove one first.", statusCode: 409);
            db.Add(photo);
            await db.RecordOncePerHour(user.UserId(), ActivityAction.InventoryChanged, null, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.Ok(new ItemPhotoResponse(photo.Id)) : problem;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Remove(
        Guid itemId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var problem = await ItemEndpoints.Change(db, itemId, async _ =>
        {
            if (await db.ItemPhotos.Where(p => p.ItemId == itemId).ExecuteDeleteAsync(ct) > 0)
                await db.RecordOncePerHour(user.UserId(), ActivityAction.InventoryChanged, null, ct);
            return null;
        }, ct);
        return problem is null ? TypedResults.NoContent() : problem;
    }
}
