using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Organizations;

public class OrganizationRequirement(Func<OrganizationRole, bool> allows) : IAuthorizationRequirement
{
    public bool Allows(OrganizationRole role) => allows(role);
}

public static class OrganizationPolicies
{
    public const string RouteKey = "organizationId";
    public const string Member = "organization-member";
    public const string ManageInvites = "organization-manage-invites";
    public const string ManageMembers = "organization-manage-members";
    public const string ViewContacts = "organization-view-contacts";
    public const string ManageContacts = "organization-manage-contacts";
    public const string ManageProductions = "organization-manage-productions";
    public const string ManageTeams = "organization-manage-teams";
    public const string ManageSchedule = "organization-manage-schedule";
    public const string ManageReports = "organization-manage-reports";
    public const string ManageInventory = "organization-manage-inventory";
    public const string LendItems = "organization-lend-items";
    public const string ManageTasks = "organization-manage-tasks";
    public const string ManageScripts = "organization-manage-scripts";
    public const string ViewActivity = "organization-view-activity";

    public static void AddOrganizationAccess(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, OrganizationAccessHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(Member, policy => Require(policy, _ => true))
            .AddPolicy(ManageInvites, policy => Require(policy, role => role.CanManageInvites()))
            .AddPolicy(ManageMembers, policy => Require(policy, role => role.CanManageMembers()))
            .AddPolicy(ViewContacts, policy => Require(policy, role => role.CanViewContacts()))
            .AddPolicy(ManageContacts, policy => Require(policy, role => role.CanManageContacts()))
            .AddPolicy(ManageProductions, policy => Require(policy, role => role.CanManageProductions()))
            .AddPolicy(ManageTeams, policy => Require(policy, role => role.CanManageTeams()))
            .AddPolicy(ManageSchedule, policy => Require(policy, role => role.CanManageSchedule()))
            .AddPolicy(ManageReports, policy => Require(policy, role => role.CanManageReports()))
            .AddPolicy(ManageInventory, policy => Require(policy, role => role.CanManageInventory()))
            .AddPolicy(LendItems, policy => Require(policy, role => role.CanLendItems()))
            .AddPolicy(ManageTasks, policy => Require(policy, role => role.CanManageTasks()))
            .AddPolicy(ManageScripts, policy => Require(policy, role => role.CanManageScripts()))
            .AddPolicy(ViewActivity, policy => Require(policy, role => role.CanViewActivity()));
    }

    private static void Require(AuthorizationPolicyBuilder policy, Func<OrganizationRole, bool> allows) =>
        policy.RequireAuthenticatedUser().AddRequirements(new OrganizationRequirement(allows));

    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

/// <summary>
/// Reads the caller's role from the database on every request, so a changed role or removal applies at once.
/// An unknown organization fails the same way as someone else's, which hides whether it exists.
/// </summary>
public class OrganizationAccessHandler(AppDbContext db, TenantContext tenant) : AuthorizationHandler<OrganizationRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, OrganizationRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || context.Resource is not HttpContext http
            || !Guid.TryParse(http.GetRouteValue(OrganizationPolicies.RouteKey)?.ToString(), out var organizationId))
            return;

        if (tenant.OrganizationId is null)
        {
            var userId = context.User.UserId();
            var role = await db.OrganizationMembers
                .IgnoreQueryFilters([AppDbContext.TenantFilter])
                .Where(m => m.OrganizationId == organizationId && m.UserId == userId)
                .Select(m => (OrganizationRole?)m.Role)
                .SingleOrDefaultAsync(http.RequestAborted);
            if (role is null) return;
            tenant.Enter(organizationId, role);
        }

        if (tenant.Role is { } current && requirement.Allows(current)) context.Succeed(requirement);
    }
}
