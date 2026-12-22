using System.Reflection;
using Microsoft.EntityFrameworkCore;
using CueResolve.Api.Proxy;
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
}

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddInfrastructure();
if (!isGeneratingOpenApi) builder.Services.AddPersistedDataProtection();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<ProxySecretMiddleware>();

// Does not touch the database, so host health checks do not keep it awake.
app.MapGet(ProxySecretMiddleware.HealthPath, () => Results.Ok()).ExcludeFromDescription();
app.MapStatusEndpoints();

if (!isGeneratingOpenApi)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

public partial class Program;
