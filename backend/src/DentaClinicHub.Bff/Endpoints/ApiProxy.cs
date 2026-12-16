using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace DentaClinicHub.Bff.Endpoints;

/// <summary>
/// Same-origin proxy from the browser to DentaClinicHub.Api (spec section 32). Not an open proxy: one route
/// (/api/v1/...), fixed destination, allowed methods, body limit, timeout. The browser's cookies never reach the API;
/// the BFF adds the user's access token from the server-side session.
/// </summary>
internal static class ApiProxy
{
    public const string RouteId = "api";
    // Patient files are up to 20 MB (task 4.6); the API sets the exact limit per endpoint.
    private const long MaxBodyBytes = 21 * 1024 * 1024;

    public static IReverseProxyBuilder AddApiProxy(this IServiceCollection services, BffOptions options)
    {
        var routes = new[]
        {
            new RouteConfig
            {
                RouteId = RouteId,
                ClusterId = "api",
                Match = new RouteMatch
                {
                    Path = "/api/v1/{**rest}",
                    Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"],
                },
                MaxRequestBodySize = MaxBodyBytes,
            },
        };
        var clusters = new[]
        {
            new ClusterConfig
            {
                ClusterId = "api",
                Destinations = new Dictionary<string, DestinationConfig>
                {
                    ["api"] = new() { Address = options.ApiBaseUrl },
                },
                HttpRequest = new Yarp.ReverseProxy.Forwarder.ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(30) },
            },
        };

        return services.AddReverseProxy()
            .LoadFromMemory(routes, clusters)
            .AddTransforms(context =>
            {
                context.CopyRequestHeaders = true;
                context.AddRequestHeaderRemove("Cookie");
                context.AddRequestHeaderRemove("Authorization");
                context.AddRequestHeaderRemove(CsrfProtection.HeaderName);
                context.AddRequestTransform(async transform =>
                {
                    var token = await transform.HttpContext.GetTokenAsync("access_token");
                    if (token is not null)
                    {
                        transform.ProxyRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    }
                });
                context.AddResponseHeader("Cache-Control", "no-store", append: false);
            });
    }

    /// <summary>Runs before the proxy: requires a session and, for mutations, passes CSRF checks.</summary>
    public static IApplicationBuilder UseApiProxyGuard(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            if (context.User.Identity?.IsAuthenticated != true)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            if (CsrfProtection.IsUnsafe(context.Request.Method)
                && await context.RequestServices.GetRequiredService<CsrfProtection>().ValidateAsync(context) is { } reason)
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: reason).ExecuteAsync(context);
                return;
            }

            await next(context);
        });
}
