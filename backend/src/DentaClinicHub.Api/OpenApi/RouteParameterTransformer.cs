using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.OpenApi;

namespace DentaClinicHub.Api.OpenApi;

/// <summary>
/// Documents route parameters that handlers do not bind themselves, e.g. {tenantId} of the tenant group, which is
/// read by <c>TenantEndpointFilter</c>. Without this the generated frontend client could not pass the tenant id.
/// </summary>
internal sealed class RouteParameterTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        // For minimal APIs RelativePath is the route pattern with constraints, e.g. api/v1/tenants/{tenantId:guid}/members.
        var template = context.Description.RelativePath;
        if (string.IsNullOrEmpty(template))
        {
            return Task.CompletedTask;
        }

        operation.Parameters ??= [];
        foreach (var parameter in RoutePatternFactory.Parse(template).Parameters)
        {
            if (operation.Parameters.Any(p => p.In == ParameterLocation.Path && p.Name == parameter.Name))
            {
                continue;
            }

            var isGuid = parameter.ParameterPolicies.Any(p => p.Content == "guid");
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = parameter.Name,
                In = ParameterLocation.Path,
                Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = isGuid ? "uuid" : null },
            });
        }

        return Task.CompletedTask;
    }
}
