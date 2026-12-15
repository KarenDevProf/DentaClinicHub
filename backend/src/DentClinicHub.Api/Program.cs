using DentClinicHub.Api;
using DentClinicHub.Application;
using DentClinicHub.Contracts.System;
using DentClinicHub.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthEndpoints();

var api = app.MapGroup("/api/v1");
api.MapGet("/info", (IHostEnvironment env) => new ApiInfoResponse(
        "DentClinicHub API",
        typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0",
        env.EnvironmentName))
    .WithName("GetApiInfo");

await app.RunAsync();
