using System.Reflection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Inventory;
using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using CueResolve.Domain.Scheduling;
using CueResolve.Domain.Scripts;
using CueResolve.Infrastructure.Identity;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, TenantContext tenant)
    : IdentityUserContext<AppUser, Guid>(options), IDataProtectionKeyContext
{
    public const string TenantFilter = "Tenant";

    // Kept in the database because the host's disk is wiped on every restart.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Production> Productions => Set<Production>();
    public DbSet<ProductionMember> ProductionMembers => Set<ProductionMember>();
    public DbSet<TaskItem> TaskItems => Set<TaskItem>();
    public DbSet<ScriptVersion> ScriptVersions => Set<ScriptVersion>();
    public DbSet<ScriptLine> ScriptLines => Set<ScriptLine>();
    public DbSet<Character> Characters => Set<Character>();
    public DbSet<Casting> Castings => Set<Casting>();
    public DbSet<SilentPart> SilentParts => Set<SilentPart>();
    public DbSet<Cue> Cues => Set<Cue>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<ScheduledEvent> ScheduledEvents => Set<ScheduledEvent>();
    public DbSet<EventCall> EventCalls => Set<EventCall>();
    public DbSet<CallSheetLink> CallSheetLinks => Set<CallSheetLink>();
    public DbSet<RehearsalReport> RehearsalReports => Set<RehearsalReport>();
    public DbSet<ReportNote> ReportNotes => Set<ReportNote>();
    public DbSet<EventScene> EventScenes => Set<EventScene>();
    public DbSet<CalendarFeed> CalendarFeeds => Set<CalendarFeed>();
    public DbSet<Unavailability> Unavailabilities => Set<Unavailability>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<ItemPhoto> ItemPhotos => Set<ItemPhoto>();
    public DbSet<ItemLoan> ItemLoans => Set<ItemLoan>();
    public DbSet<ItemReservation> ItemReservations => Set<ItemReservation>();
    public DbSet<StockCheck> StockChecks => Set<StockCheck>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();

    /// <summary>Read by the query filters each time a query runs.</summary>
    public Guid? CurrentOrganizationId => tenant.OrganizationId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(u => u.DisplayName).HasMaxLength(200);

        builder.Entity<Organization>(organization =>
        {
            organization.Property(o => o.Name).HasMaxLength(Organization.NameMaxLength);
            organization.Property(o => o.TimeZone).HasMaxLength(64);
            organization.HasQueryFilter(TenantFilter, o => o.Id == CurrentOrganizationId);
        });

        builder.Entity<OrganizationMember>(member =>
        {
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(32);
            member.HasIndex(m => new { m.OrganizationId, m.UserId }).IsUnique();
            member.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId);
        });

        builder.Entity<Invite>(invite =>
        {
            invite.Property(i => i.Role).HasConversion<string>().HasMaxLength(32);
            invite.Property(i => i.TokenHash).HasMaxLength(64);
            invite.HasIndex(i => i.TokenHash).IsUnique();
            invite.HasOne<AppUser>().WithMany().HasForeignKey(i => i.CreatedByUserId);
            invite.HasOne<Contact>().WithMany().HasForeignKey(i => i.ContactId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Contact>(contact =>
        {
            contact.Property(c => c.Name).HasMaxLength(Contact.NameMaxLength);
            contact.Property(c => c.Phone).HasMaxLength(Contact.PhoneMaxLength);
            contact.Property(c => c.Email).HasMaxLength(Contact.EmailMaxLength);
            contact.Property(c => c.Note).HasMaxLength(Contact.NoteMaxLength);
            contact.HasIndex(c => new { c.OrganizationId, c.UserId }).IsUnique();
            contact.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Production>(production =>
        {
            production.Property(p => p.Title).HasMaxLength(Production.TitleMaxLength);
            production.Property(p => p.Description).HasMaxLength(Production.DescriptionMaxLength);
            production.Property(p => p.Status).HasConversion<string>().HasMaxLength(32);
        });

        builder.Entity<ProductionMember>(member =>
        {
            member.Property(m => m.Department).HasConversion<string>().HasMaxLength(32);
            member.Property(m => m.JobTitle).HasMaxLength(ProductionMember.JobTitleMaxLength);
            member.HasIndex(m => new { m.ProductionId, m.ContactId, m.Department }).IsUnique();
            member.HasOne<Production>().WithMany().HasForeignKey(m => m.ProductionId).OnDelete(DeleteBehavior.Cascade);
            member.HasOne<Contact>().WithMany().HasForeignKey(m => m.ContactId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TaskItem>(task =>
        {
            task.Property(t => t.Title).HasMaxLength(TaskItem.TitleMaxLength);
            task.Property(t => t.Note).HasMaxLength(TaskItem.NoteMaxLength);
            task.Property(t => t.Department).HasConversion<string>().HasMaxLength(32);
            task.Property(t => t.Status).HasConversion<string>().HasMaxLength(32);
            task.HasOne<Production>().WithMany().HasForeignKey(t => t.ProductionId).OnDelete(DeleteBehavior.Cascade);
            task.HasOne<Contact>().WithMany().HasForeignKey(t => t.ContactId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ScriptVersion>(version =>
        {
            version.Property(v => v.Name).HasMaxLength(ScriptVersion.NameMaxLength);
            version.Property(v => v.Status).HasConversion<string>().HasMaxLength(32);
            // One draft and one current version, but any number of replaced ones.
            version.HasIndex(v => new { v.ProductionId, v.Status }).IsUnique().HasFilter("\"Status\" <> 'Replaced'");
            version.HasOne<Production>().WithMany().HasForeignKey(v => v.ProductionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ScriptLine>(line =>
        {
            line.Property(l => l.Kind).HasConversion<string>().HasMaxLength(32);
            line.Property(l => l.Text).HasMaxLength(ScriptLine.TextMaxLength);
            line.Property(l => l.Speaker).HasMaxLength(ScriptLine.SpeakerMaxLength);
            line.HasIndex(l => new { l.VersionId, l.Position });
            line.HasOne<ScriptVersion>().WithMany().HasForeignKey(l => l.VersionId).OnDelete(DeleteBehavior.Cascade);
            line.ToTable(t => t.HasCheckConstraint("CK_ScriptLines_Speaker", "(\"Kind\" = 'Speech') = (\"Speaker\" IS NOT NULL)"));
        });

        builder.Entity<Character>(character =>
        {
            character.Property(c => c.Name).HasMaxLength(ScriptLine.SpeakerMaxLength);
            character.HasIndex(c => new { c.ProductionId, c.Name }).IsUnique();
            character.HasOne<Production>().WithMany().HasForeignKey(c => c.ProductionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Casting>(casting =>
        {
            casting.Property(c => c.Part).HasConversion<string>().HasMaxLength(32);
            casting.HasIndex(c => new { c.CharacterId, c.ContactId }).IsUnique();
            casting.HasOne<Character>().WithMany().HasForeignKey(c => c.CharacterId).OnDelete(DeleteBehavior.Cascade);
            casting.HasOne<Contact>().WithMany().HasForeignKey(c => c.ContactId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SilentPart>(part =>
        {
            part.HasIndex(p => new { p.LineId, p.CharacterId }).IsUnique();
            part.HasOne<Character>().WithMany().HasForeignKey(p => p.CharacterId).OnDelete(DeleteBehavior.Cascade);
            part.HasOne<ScriptLine>().WithMany().HasForeignKey(p => p.LineId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Cue>(cue =>
        {
            cue.Property(c => c.Type).HasConversion<string>().HasMaxLength(32);
            cue.Property(c => c.Place).HasConversion<string>().HasMaxLength(32);
            cue.Property(c => c.Number).HasPrecision(6, 2);
            cue.Property(c => c.Word).HasMaxLength(Cue.WordMaxLength);
            cue.Property(c => c.StandbyNote).HasMaxLength(Cue.NoteMaxLength);
            cue.Property(c => c.GoNote).HasMaxLength(Cue.NoteMaxLength);
            cue.Property(c => c.LostLine).HasMaxLength(Cue.LostLineMaxLength);
            cue.HasIndex(c => new { c.VersionId, c.Type, c.Number }).IsUnique();
            cue.HasOne<ScriptVersion>().WithMany().HasForeignKey(c => c.VersionId).OnDelete(DeleteBehavior.Cascade);
            // Deleting a line that has cues is refused before it gets here. This is for whole versions.
            cue.HasOne<ScriptLine>().WithMany().HasForeignKey(c => c.LineId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Venue>(venue =>
        {
            venue.Property(v => v.Name).HasMaxLength(Venue.NameMaxLength);
            venue.Property(v => v.Address).HasMaxLength(Venue.AddressMaxLength);
            venue.Property(v => v.Note).HasMaxLength(Venue.NoteMaxLength);
        });

        // The AddSchedule migration also adds a constraint EF cannot describe: no two events at once in one venue.
        builder.HasPostgresExtension("btree_gist");
        builder.Entity<ScheduledEvent>(scheduled =>
        {
            scheduled.Property(e => e.Type).HasConversion<string>().HasMaxLength(32);
            scheduled.Property(e => e.Title).HasMaxLength(ScheduledEvent.TitleMaxLength);
            scheduled.Property(e => e.Note).HasMaxLength(ScheduledEvent.NoteMaxLength);
            scheduled.Property(e => e.OverrideReason).HasMaxLength(ScheduledEvent.OverrideReasonMaxLength);
            scheduled.HasIndex(e => new { e.OrganizationId, e.StartsAt });
            scheduled.HasOne<Production>().WithMany().HasForeignKey(e => e.ProductionId).OnDelete(DeleteBehavior.Cascade);
            scheduled.HasOne<Venue>().WithMany().HasForeignKey(e => e.VenueId).OnDelete(DeleteBehavior.Restrict);
            scheduled.ToTable(t => t.HasCheckConstraint("CK_ScheduledEvents_Order", "\"EndsAt\" > \"StartsAt\""));
        });

        builder.Entity<EventCall>(call =>
        {
            call.Property(c => c.Reply).HasConversion<string>().HasMaxLength(32);
            call.Property(c => c.Attendance).HasConversion<string>().HasMaxLength(32);
            call.HasIndex(c => new { c.EventId, c.ContactId }).IsUnique();
            call.HasOne<ScheduledEvent>().WithMany().HasForeignKey(c => c.EventId).OnDelete(DeleteBehavior.Cascade);
            call.HasOne<Contact>().WithMany().HasForeignKey(c => c.ContactId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EventScene>(scene =>
        {
            scene.Property(s => s.Act).HasMaxLength(ScriptLine.TextMaxLength);
            scene.Property(s => s.Title).HasMaxLength(ScriptLine.TextMaxLength);
            scene.HasOne<ScheduledEvent>().WithMany().HasForeignKey(s => s.EventId).OnDelete(DeleteBehavior.Cascade);
            scene.HasOne<ScriptLine>().WithMany().HasForeignKey(s => s.LineId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<RehearsalReport>(report =>
        {
            report.Property(r => r.WorkDone).HasMaxLength(RehearsalReport.TextMaxLength);
            report.Property(r => r.Notes).HasMaxLength(RehearsalReport.TextMaxLength);
            report.Property(r => r.Incidents).HasMaxLength(RehearsalReport.TextMaxLength);
            report.Ignore(r => r.IsEmpty);
            report.HasIndex(r => r.EventId).IsUnique();
            report.HasOne<ScheduledEvent>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ReportNote>(note =>
        {
            note.Property(n => n.Text).HasMaxLength(ReportNote.TextMaxLength);
            note.Property(n => n.Department).HasConversion<string>().HasMaxLength(32);
            note.HasOne<ScheduledEvent>().WithMany().HasForeignKey(n => n.EventId).OnDelete(DeleteBehavior.Cascade);
            note.HasOne<TaskItem>().WithMany().HasForeignKey(n => n.TaskId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<CallSheetLink>(link =>
        {
            link.Property(l => l.TokenHash).HasMaxLength(64);
            link.HasIndex(l => l.TokenHash).IsUnique();
            link.HasOne<ScheduledEvent>().WithMany().HasForeignKey(l => l.EventId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CalendarFeed>(feed =>
        {
            feed.Property(f => f.TokenHash).HasMaxLength(64);
            feed.HasIndex(f => f.TokenHash).IsUnique();
            feed.HasIndex(f => f.MemberId).IsUnique();
            feed.HasOne<OrganizationMember>().WithMany().HasForeignKey(f => f.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Unavailability>(unavailability =>
        {
            unavailability.Property(u => u.Reason).HasMaxLength(Unavailability.ReasonMaxLength);
            unavailability.HasOne<Contact>().WithMany().HasForeignKey(u => u.ContactId).OnDelete(DeleteBehavior.Cascade);
            unavailability.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Unavailabilities_Days", "\"LastDay\" >= \"FirstDay\"");
                t.HasCheckConstraint("CK_Unavailabilities_Times",
                    "(\"StartTime\" IS NULL) = (\"EndTime\" IS NULL) AND (\"StartTime\" IS NULL OR \"EndTime\" > \"StartTime\")");
            });
        });

        builder.Entity<InventoryItem>(item =>
        {
            item.Property(i => i.Code).HasMaxLength(InventoryItem.CodeLength);
            item.Property(i => i.Name).HasMaxLength(InventoryItem.NameMaxLength);
            item.Property(i => i.Category).HasConversion<string>().HasMaxLength(32);
            item.Property(i => i.Condition).HasConversion<string>().HasMaxLength(32);
            item.Property(i => i.Size).HasMaxLength(InventoryItem.SizeMaxLength);
            item.Property(i => i.Place).HasMaxLength(InventoryItem.PlaceMaxLength);
            item.Property(i => i.Note).HasMaxLength(InventoryItem.NoteMaxLength);
            item.HasIndex(i => new { i.OrganizationId, i.Code }).IsUnique();
        });

        builder.Entity<ItemPhoto>(photo =>
        {
            photo.HasIndex(p => p.ItemId).IsUnique();
            photo.HasOne<InventoryItem>().WithMany().HasForeignKey(p => p.ItemId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ItemLoan>(loan =>
        {
            loan.Property(l => l.ConditionOut).HasConversion<string>().HasMaxLength(32);
            loan.Property(l => l.ConditionBack).HasConversion<string>().HasMaxLength(32);
            loan.Property(l => l.NoteOut).HasMaxLength(ItemLoan.NoteMaxLength);
            loan.Property(l => l.NoteBack).HasMaxLength(ItemLoan.NoteMaxLength);
            // An item that was ever lent is retired, not deleted.
            loan.HasOne<InventoryItem>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
            // Deleting either is refused while something is out. This is for the history.
            loan.HasOne<Production>().WithMany().HasForeignKey(l => l.ProductionId).OnDelete(DeleteBehavior.SetNull);
            loan.HasOne<Contact>().WithMany().HasForeignKey(l => l.ContactId).OnDelete(DeleteBehavior.SetNull);
            loan.ToTable(t => t.HasCheckConstraint("CK_ItemLoans_Count", "\"Count\" > 0"));
        });

        builder.Entity<ItemReservation>(reservation =>
        {
            reservation.HasOne<InventoryItem>().WithMany().HasForeignKey(r => r.ItemId).OnDelete(DeleteBehavior.Cascade);
            reservation.HasOne<Production>().WithMany().HasForeignKey(r => r.ProductionId).OnDelete(DeleteBehavior.Cascade);
            reservation.ToTable(t =>
            {
                t.HasCheckConstraint("CK_ItemReservations_Count", "\"Count\" > 0");
                t.HasCheckConstraint("CK_ItemReservations_Days", "\"ToDay\" >= \"FromDay\"");
            });
        });

        builder.Entity<StockCheck>().Property(c => c.Place).HasMaxLength(InventoryItem.PlaceMaxLength);

        builder.Entity<StockCount>(count =>
        {
            count.Property(c => c.Condition).HasConversion<string>().HasMaxLength(32);
            count.Property(c => c.ConditionThen).HasConversion<string>().HasMaxLength(32);
            count.Property(c => c.Note).HasMaxLength(StockCount.NoteMaxLength);
            count.HasIndex(c => new { c.CheckId, c.ItemId }).IsUnique();
            count.HasOne<StockCheck>().WithMany().HasForeignKey(c => c.CheckId).OnDelete(DeleteBehavior.Cascade);
            count.HasOne<InventoryItem>().WithMany().HasForeignKey(c => c.ItemId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ActivityEntry>(entry =>
        {
            entry.Property(e => e.Action).HasConversion<string>().HasMaxLength(32);
            entry.Property(e => e.EventType).HasConversion<string>().HasMaxLength(32);
            entry.Property(e => e.Role).HasConversion<string>().HasMaxLength(32);
            entry.Property(e => e.PreviousRole).HasConversion<string>().HasMaxLength(32);
            entry.Property(e => e.Subject).HasMaxLength(Contact.NameMaxLength);
            entry.Property(e => e.ProductionTitle).HasMaxLength(Production.TitleMaxLength);
            entry.HasIndex(e => new { e.OrganizationId, e.Id });
            entry.HasOne<AppUser>().WithMany().HasForeignKey(e => e.ActorUserId);
        });

        // Every tenant-owned type gets its filter and foreign key here, so a new one cannot be forgotten.
        var configure = typeof(AppDbContext).GetMethod(nameof(ConfigureTenantOwned), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in builder.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(ITenantOwned).IsAssignableFrom).ToList())
            configure.MakeGenericMethod(type).Invoke(this, [builder]);
    }

    private void ConfigureTenantOwned<T>(ModelBuilder builder) where T : class, ITenantOwned
    {
        builder.Entity<T>().HasQueryFilter(TenantFilter, e => e.OrganizationId == CurrentOrganizationId);
        builder.Entity<T>().HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId);
    }
}
