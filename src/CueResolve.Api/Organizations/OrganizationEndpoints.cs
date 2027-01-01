using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using CueResolve.Api.Activity;
using CueResolve.Api.Contacts;
using CueResolve.Api.Inventory;
using CueResolve.Api.Productions;
using CueResolve.Api.Scheduling;
using CueResolve.Domain.Activity;
using CueResolve.Domain.Contacts;
using CueResolve.Domain.Organizations;
using CueResolve.Infrastructure.Persistence;
using CueResolve.Infrastructure.Tenancy;

namespace CueResolve.Api.Organizations;

public record OrganizationResponse(Guid Id, string Name, OrganizationRole Role, string TimeZone);

public record CreateOrganizationRequest([Required, MaxLength(Organization.NameMaxLength)] string Name);

public static class OrganizationEndpoints
{
    public const int MaxAdministered = 10;

    public static void MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        var organizations = app.MapGroup("/api/orgs");
        organizations.MapGet("", List).WithName("ListOrganizations");
        organizations.MapPost("", Create).WithName("CreateOrganization").ProducesProblem(StatusCodes.Status409Conflict);

        var organization = organizations.MapGroup($"/{{{OrganizationPolicies.RouteKey}:guid}}")
            .RequireAuthorization(OrganizationPolicies.Member)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                // The access policy reads this value, not the handlers, so OpenAPI would not list it.
                (operation.Parameters ??= []).Insert(0, new OpenApiParameter
                {
                    Name = OrganizationPolicies.RouteKey,
                    In = ParameterLocation.Path,
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                });
                return Task.CompletedTask;
            });
        organization.MapOverviewEndpoints();
        organization.MapActivityEndpoints();
        organization.MapMemberEndpoints();
        organization.MapInviteEndpoints();
        organization.MapContactEndpoints();
        organization.MapProductionEndpoints();
        organization.MapVenueEndpoints();
        organization.MapEventEndpoints();
        organization.MapCalendarFeedEndpoints();
        organization.MapUnavailabilityEndpoints();
        organization.MapInventoryEndpoints();
    }

    private static async Task<List<OrganizationResponse>> List(ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var userId = user.UserId();
        return await db.OrganizationMembers
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .Where(m => m.UserId == userId)
            .Join(db.Organizations, m => m.OrganizationId, o => o.Id, (m, o) => new { o.Id, o.Name, m.Role, o.TimeZone })
            .OrderBy(o => o.Name).ThenBy(o => o.Id)
            .Select(o => new OrganizationResponse(o.Id, o.Name, o.Role, o.TimeZone))
            .ToListAsync(ct);
    }

    private static async Task<Results<Created<OrganizationResponse>, ProblemHttpResult>> Create(
        CreateOrganizationRequest request, ClaimsPrincipal user, AppDbContext db, TenantContext tenant, CancellationToken ct)
    {
        var userId = user.UserId();
        var administered = await db.OrganizationMembers
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .CountAsync(m => m.UserId == userId && m.Role == OrganizationRole.Admin, ct);
        if (administered >= MaxAdministered)
            return TypedResults.Problem($"You can be the admin of up to {MaxAdministered} organizations.", statusCode: 409);

        var now = DateTimeOffset.UtcNow;
        var organization = new Organization { Name = request.Name.Trim(), CreatedAt = now };
        tenant.Enter(organization.Id, OrganizationRole.Admin);
        db.Add(organization);
        db.Add(new OrganizationMember { UserId = userId, Role = OrganizationRole.Admin, JoinedAt = now });
        var creator = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        db.Add(Contact.ForUser(userId, creator.DisplayName, creator.Email, now));
        db.Record(userId, ActivityAction.OrganizationCreated);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created(
            (string?)null,
            new OrganizationResponse(organization.Id, organization.Name, OrganizationRole.Admin, organization.TimeZone));
    }
}
