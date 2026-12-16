using DentaClinicHub.Application;
using DentaClinicHub.Infrastructure;
using Infrastructure = DentaClinicHub.Infrastructure;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.Worker;
using DentaClinicHub.Worker.Jobs;
using DentaClinicHub.Worker.Security;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;

// Background processing (spec section 04, ADR 0018): outbox delivery, scheduled housekeeping, Hangfire dashboard.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

var workerOptions = builder.Configuration.GetSection(WorkerOptions.Section).Get<WorkerOptions>() ?? new WorkerOptions();
if (string.IsNullOrWhiteSpace(workerOptions.Dashboard.Authority))
{
    // Fail at startup, not on the first request: the dashboard must never run without its sign-in.
    throw new InvalidOperationException("Worker:Dashboard:Authority (Keycloak realm URL) is not configured.");
}

builder.Services.AddProblemDetails();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOutboxProcessing(builder.Configuration, runDispatcherLoop: workerOptions.ProcessingEnabled);
builder.Services.AddScoped<MaintenanceJobs>();
builder.Services.AddScoped<RecallJobs>();

// Hangfire keeps its tables in the "hangfire" schema of the application database; no extra infrastructure.
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(
        () => new SqlConnection(builder.Configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.")),
        new SqlServerStorageOptions
        {
            SchemaName = "hangfire",
            PrepareSchemaIfNecessary = true,
            QueuePollInterval = TimeSpan.FromSeconds(15),
        }));
if (workerOptions.ProcessingEnabled)
{
    builder.Services.AddHangfireServer(o =>
    {
        o.WorkerCount = workerOptions.HangfireWorkerCount;
        o.ServerName = $"worker-{Environment.MachineName}";
    });
}

builder.Services.AddHealthChecks()
    .AddCheck<HangfireStorageHealthCheck>("hangfire", HealthStatus.Unhealthy, [Infrastructure.DependencyInjection.ReadyTag], TimeSpan.FromSeconds(5));

// Dashboard sign-in: Keycloak (code + PKCE), session in an HttpOnly cookie. Only the realm role "superadmin" gets in.
const CookieSecurePolicy cookieSecurity = CookieSecurePolicy.Always;
builder.Services.AddAuthentication(o =>
    {
        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        o.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(o =>
    {
        o.Cookie.Name = "__Host-dch-worker";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = cookieSecurity;
        o.ExpireTimeSpan = TimeSpan.FromHours(1);
        o.SlidingExpiration = false;
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    })
    .AddOpenIdConnect(o =>
    {
        var dashboard = workerOptions.Dashboard;
        o.Authority = dashboard.Authority;
        o.ClientId = dashboard.ClientId;
        o.ClientSecret = dashboard.ClientSecret;
        o.RequireHttpsMetadata = dashboard.RequireHttpsMetadata;
        o.ResponseType = "code";
        o.UsePkce = true;
        o.SaveTokens = false;
        o.MapInboundClaims = false;
        o.Scope.Clear();
        o.Scope.Add("openid");
        o.Scope.Add("profile");
        o.TokenValidationParameters.NameClaimType = "name";
        o.TokenValidationParameters.RoleClaimType = SuperAdmin.RoleClaim;
        o.CorrelationCookie.SecurePolicy = cookieSecurity;
        o.NonceCookie.SecurePolicy = cookieSecurity;
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(SuperAdmin.Policy, p => p.RequireAuthenticatedUser().RequireRole(SuperAdmin.Role));
builder.Services.AddAntiforgery();

var app = builder.Build();

// The Worker never migrates (the API's "migrate" step does). It waits for the schema it was built for.
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().WaitUntilUpToDateAsync(
        workerOptions.DatabaseWaitTimeout, TimeSpan.FromSeconds(5), app.Lifetime.ApplicationStopping);
}

if (workerOptions.ProcessingEnabled)
{
    MaintenanceJobs.Register(app.Services.GetRequiredService<IRecurringJobManager>());
    RecallJobs.Register(app.Services.GetRequiredService<IRecurringJobManager>());
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "same-origin";
    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// /health/live — the process is up; /health/ready — SQL Server, the application database and Hangfire storage.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(Infrastructure.DependencyInjection.ReadyTag),
});

app.MapHangfireDashboard("/jobs", new DashboardOptions
    {
        Authorization = [new SuperAdminDashboardFilter()],
        AsyncAuthorization = [],
        DashboardTitle = "DentaClinicHub Worker",
        DisplayStorageConnectionString = false,
        AppPath = null,
    })
    .RequireAuthorization(SuperAdmin.Policy);

await app.RunAsync();
