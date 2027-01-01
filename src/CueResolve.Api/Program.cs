using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Activity;
using CueResolve.Api.Auth;
using CueResolve.Api.Organizations;
using CueResolve.Api.Proxy;
using CueResolve.Api.Scheduling;
using CueResolve.Api.Security;
using CueResolve.Api.Status;
using CueResolve.Infrastructure;
using CueResolve.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// The build runs this file once to generate openapi.json; no database or secrets exist then.
var isGeneratingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

if (builder.Environment.IsProduction() && !isGeneratingOpenApi)
{
    if (string.IsNullOrEmpty(builder.Configuration[ProxySecretMiddleware.ConfigKey]))
        throw new InvalidOperationException("Proxy:Secret must be set in production.");
    if (string.IsNullOrEmpty(builder.Configuration.GetConnectionString("Default")))
        throw new InvalidOperationException("ConnectionStrings:Default must be set in production.");
    if (string.IsNullOrEmpty(builder.Configuration[AuthSetup.ClientIdKey])
        || string.IsNullOrEmpty(builder.Configuration[AuthSetup.ClientSecretKey]))
        throw new InvalidOperationException("Google:ClientId and Google:ClientSecret must be set in production.");
}

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    // Without this, a request that leaves out the role would silently mean Admin.
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
});
builder.Services.AddInfrastructure();
builder.Services.AddAuth(builder.Configuration);
builder.Services.AddOrganizationAccess();
builder.Services.AddRateLimits();
builder.Services.AddSingleton<CalendarFeedCache>();
if (!isGeneratingOpenApi) builder.Services.AddPersistedDataProtection();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<ProxySecretMiddleware>();
app.UseMiddleware<SameOriginMiddleware>();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Does not touch the database, so host health checks do not keep it awake.
app.MapGet(ProxySecretMiddleware.HealthPath, () => Results.Ok()).AllowAnonymous().ExcludeFromDescription();
app.MapStatusEndpoints();
app.MapAuthEndpoints();
app.MapOrganizationEndpoints();
app.MapInviteLinkEndpoints();
app.MapCalendarFile();
app.MapSharedCallSheet();

if (!isGeneratingOpenApi)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await ActivityLog.DeleteExpired(db);
}

app.Run();

public partial class Program;
