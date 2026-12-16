using DentaClinicHub.Api.OpenApi;
using DentaClinicHub.Api;
using DentaClinicHub.Api.Cli;
using DentaClinicHub.Api.Endpoints;
using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application;
using DentaClinicHub.Contracts.System;
using DentaClinicHub.Infrastructure;
using DentaClinicHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi(o => o.AddOperationTransformer<RouteParameterTransformer>());
builder.Services.AddHttpContextAccessor();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<CurrentUser>();

// Access tokens from Keycloak, obtained by the BFF (web) or by mobile apps (later) — spec section 06.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Authority = Keycloak realm (metadata, signing keys); Audience = dentaclinichub-api (added by the BFF client
        // audience mapper). Issuer, audience, lifetime and signature are all validated.
        builder.Configuration.GetSection("Auth").Bind(options);
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "name";
        options.TokenValidationParameters.ValidateIssuer = true;
        options.TokenValidationParameters.ValidateAudience = true;
        options.TokenValidationParameters.ValidateLifetime = true;
        options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
        var validIssuer = builder.Configuration["Auth:ValidIssuer"];
        if (!string.IsNullOrEmpty(validIssuer))
        {
            options.TokenValidationParameters.ValidIssuer = validIssuer;
        }
    });
builder.Services.AddAuthorization();

var app = builder.Build();

if (AdminCommands.IsCommand(args))
{
    return await AdminCommands.RunAsync(app, args);
}

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    // Local development only. Production runs "migrate" as a separate deployment step (spec section 18).
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync(app.Lifetime.ApplicationStopping);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthEndpoints();

var api = app.MapGroup("/api/v1");
api.MapGet("/info", (IHostEnvironment env) => new ApiInfoResponse(
        "DentaClinicHub API",
        typeof(ApiMarker).Assembly.GetName().Version?.ToString() ?? "0.0.0",
        env.EnvironmentName))
    .WithName("GetApiInfo");
api.MapTenancyEndpoints();
api.MapClinicEndpoints();
api.MapStaffEndpoints();
api.MapCatalogEndpoints();
api.MapPatientEndpoints();
api.MapAppointmentEndpoints();
api.MapRecallEndpoints();
api.MapClinicalEndpoints();
api.MapTreatmentPlanEndpoints();
api.MapFileEndpoints();
api.MapImportEndpoints();

await app.RunAsync();
return 0;
