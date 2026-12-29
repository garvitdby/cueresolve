using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Contacts;
using CueResolve.Infrastructure.Persistence;

namespace CueResolve.Api.Contacts;

public static class ContactLinking
{
    /// <summary>
    /// Gives a joining member their contact. Runs inside the join's transaction, with the organization locked.
    /// Returns false when a personal link's contact has since been linked to someone else.
    /// </summary>
    public static async Task<bool> Link(AppDbContext db, Guid userId, Guid? contactId, DateTimeOffset now, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        ContactDetails.TryCleanEmail(user.Email, out var email);

        Contact? contact;
        if (contactId is not null)
        {
            contact = await db.Contacts.SingleOrDefaultAsync(c => c.Id == contactId && c.UserId == null, ct);
            if (contact is null) return false;
            await Unlink(db, userId, ct);
        }
        else
        {
            contact = await db.Contacts.SingleOrDefaultAsync(c => c.UserId == userId, ct);
            if (contact is null && email is not null && user.EmailConfirmed)
            {
                // Two contacts can share an address, and then only a manager can say which one this is.
                var matches = await db.Contacts.Where(c => c.UserId == null && c.Email == email).Take(2).ToListAsync(ct);
                if (matches.Count == 1) contact = matches[0];
            }
        }

        if (contact is null)
        {
            db.Add(Contact.ForUser(userId, user.DisplayName, user.Email, now));
            return true;
        }
        contact.UserId = userId;
        contact.Email ??= email;
        await RevokePersonalInvites(db, contact.Id, now, ct);
        return true;
    }

    /// <summary>
    /// The group keeps its record of the person; only the login goes. Their private reasons go too,
    /// because the contact may later be merged into someone else's or linked to another login.
    /// </summary>
    public static async Task Unlink(AppDbContext db, Guid userId, CancellationToken ct)
    {
        var own = db.Contacts.Where(c => c.UserId == userId);
        await db.Unavailabilities.Where(u => u.Reason != null && own.Any(c => c.Id == u.ContactId))
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.Reason, (string?)null), ct);
        await own.ExecuteUpdateAsync(set => set.SetProperty(c => c.UserId, (Guid?)null), ct);
    }

    public static Task<int> RevokePersonalInvites(AppDbContext db, Guid contactId, DateTimeOffset now, CancellationToken ct) =>
        db.Invites.Where(i => i.ContactId == contactId && i.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.RevokedAt, now), ct);
}
