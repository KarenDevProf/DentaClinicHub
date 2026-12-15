using DentClinicHub.Bff;
using DentClinicHub.Bff.Endpoints;
using DentClinicHub.Bff.Session;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Serilog;

// Backend-for-frontend for the web apps (spec sections 06 and 32, v2.1 §5): owns the OIDC session,
// keeps tokens on the server and proxies /api/v1 to the API with the user's access token.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var bffOptions = builder.Configuration.GetSection(BffOptions.Section).Get<BffOptions>() ?? new BffOptions();
builder.Services.Configure<BffOptions>(builder.Configuration.GetSection(BffOptions.Section));

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("DentClinicHub.Bff");
if (builder.Configuration["Bff:DataProtectionKeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// Cookies are always Secure. Browsers accept Secure cookies from http://localhost, so local development works too.
const CookieSecurePolicy cookieSecurity = CookieSecurePolicy.Always;

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSingleton<DistributedCacheTicketStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient();
builder.Services.AddSingleton<TokenRefresher>();
builder.Services.AddScoped<CsrfProtection>();
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = CsrfProtection.HeaderName;
    o.Cookie.Name = bffOptions.CookieName + "-csrf";
    o.Cookie.SameSite = SameSiteMode.Strict;

    // Antiforgery refuses "Always" on plain HTTP; production is HTTPS-only, so the cookie is Secure there.
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

builder.Services.AddAuthentication(o =>
    {
        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        o.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        o.DefaultSignOutScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(o =>
    {
        o.Cookie.Name = bffOptions.CookieName;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = cookieSecurity;
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = ctx => ctx.HttpContext.RequestServices.GetRequiredService<TokenRefresher>().ValidatePrincipalAsync(ctx);
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    })
    .AddOpenIdConnect(o =>
    {
        o.Authority = bffOptions.Oidc.Authority;
        o.ClientId = bffOptions.Oidc.ClientId;
        o.ClientSecret = bffOptions.Oidc.ClientSecret;
        o.RequireHttpsMetadata = bffOptions.Oidc.RequireHttpsMetadata;
        o.ResponseType = "code";
        o.UsePkce = true;
        o.SaveTokens = true;
        o.GetClaimsFromUserInfoEndpoint = true;
        o.MapInboundClaims = false;
        o.Scope.Clear();
        o.Scope.Add("openid");
        o.Scope.Add("profile");
        o.Scope.Add("email");
        o.TokenValidationParameters.NameClaimType = "name";
        o.CorrelationCookie.SecurePolicy = cookieSecurity;
        o.NonceCookie.SecurePolicy = o.CorrelationCookie.SecurePolicy;
    });

builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<DistributedCacheTicketStore>((o, store) => o.SessionStore = store);

builder.Services.AddAuthorization();
builder.Services.AddApiProxy(bffOptions);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    await next(context);
});

app.UseAuthentication();
app.UseAuthorization();
app.UseApiProxyGuard();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
app.MapBffEndpoints();
app.MapReverseProxy();

await app.RunAsync();
