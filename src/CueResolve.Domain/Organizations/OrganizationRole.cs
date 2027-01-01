namespace CueResolve.Domain.Organizations;

// Stored by name in the database, so renaming a value needs a data migration.
public enum OrganizationRole
{
    Admin,
    ProductionManager,
    StageManager,
    BoxOffice,
    Cast,
    Crew,
}

public static class OrganizationRoleRules
{
    public static bool CanManageMembers(this OrganizationRole role) => role == OrganizationRole.Admin;

    public static bool CanManageInvites(this OrganizationRole role) =>
        role is OrganizationRole.Admin or OrganizationRole.ProductionManager;

    public static bool CanManageContacts(this OrganizationRole role) =>
        role is OrganizationRole.Admin or OrganizationRole.ProductionManager;

    /// <summary>Stage managers phone people about calls, so they see details they cannot change.</summary>
    public static bool CanViewContacts(this OrganizationRole role) =>
        role.CanManageContacts() || role == OrganizationRole.StageManager;

    public static bool CanManageProductions(this OrganizationRole role) =>
        role is OrganizationRole.Admin or OrganizationRole.ProductionManager;

    /// <summary>Choosing people needs the contact list, so this must never allow more than CanViewContacts.</summary>
    public static bool CanManageTeams(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Events and venues.</summary>
    public static bool CanManageSchedule(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Attendance and rehearsal reports, which can mention injuries. Nobody else may learn anything from them.</summary>
    public static bool CanManageReports(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Adding and editing items. Every member sees them.</summary>
    public static bool CanManageInventory(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Lending items and taking them back, seeing who has them, and counting them in a stock check.</summary>
    public static bool CanLendItems(this OrganizationRole role) =>
        role.CanManageInventory() || role == OrganizationRole.Crew;

    /// <summary>Everything about tasks. The person a task is assigned to can also change its status.</summary>
    public static bool CanManageTasks(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Importing and correcting scripts, seeing drafts, casting, and cues. Every member reads the published script, the cast and the cues.</summary>
    public static bool CanManageScripts(this OrganizationRole role) =>
        role.CanManageProductions() || role == OrganizationRole.StageManager;

    /// <summary>Entries name contacts, which most roles may not see.</summary>
    public static bool CanViewActivity(this OrganizationRole role) =>
        role is OrganizationRole.Admin or OrganizationRole.ProductionManager;

    /// <summary>Nobody can hand out more access than they have.</summary>
    public static bool CanInvite(this OrganizationRole role, OrganizationRole invited) =>
        role.CanManageInvites() && (invited != OrganizationRole.Admin || role == OrganizationRole.Admin);
}
