using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Catalog;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>Service catalog and prices (task 2.5). Read: Clinics.Read (reception needs prices); change: Clinics.Manage.</summary>
internal static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this RouteGroupBuilder api)
    {
        var catalog = api.MapTenantGroup().WithTags("Catalog");

        catalog.MapGet("/service-categories", (CatalogService s, CancellationToken ct) => s.GetCategoriesAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetServiceCategories");

        catalog.MapPost("/service-categories", (SaveCategoryRequest request, CatalogService s, CancellationToken ct) => s.CreateCategoryAsync(request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateServiceCategory");

        catalog.MapPut("/service-categories/{categoryId:guid}", (Guid categoryId, SaveCategoryRequest request, CatalogService s, CancellationToken ct) =>
                s.RenameCategoryAsync(categoryId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RenameServiceCategory");

        catalog.MapPost("/service-categories/{categoryId:guid}/archive", (Guid categoryId, CatalogService s, CancellationToken ct) =>
                s.SetCategoryArchivedAsync(categoryId, true, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ArchiveServiceCategory");

        catalog.MapPost("/service-categories/{categoryId:guid}/restore", (Guid categoryId, CatalogService s, CancellationToken ct) =>
                s.SetCategoryArchivedAsync(categoryId, false, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RestoreServiceCategory");

        catalog.MapGet("/services", (CatalogService s, CancellationToken ct) => s.GetServicesAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetServices");

        catalog.MapPost("/services", (SaveServiceRequest request, CatalogService s, CancellationToken ct) => s.CreateServiceAsync(request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateService");

        catalog.MapPut("/services/{serviceId:guid}", (Guid serviceId, SaveServiceRequest request, CatalogService s, CancellationToken ct) =>
                s.UpdateServiceAsync(serviceId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("UpdateService");

        catalog.MapPost("/services/{serviceId:guid}/archive", (Guid serviceId, CatalogService s, CancellationToken ct) => s.SetServiceArchivedAsync(serviceId, true, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ArchiveService");

        catalog.MapPost("/services/{serviceId:guid}/restore", (Guid serviceId, CatalogService s, CancellationToken ct) => s.SetServiceArchivedAsync(serviceId, false, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RestoreService");

        catalog.MapPut("/services/{serviceId:guid}/doctors", (Guid serviceId, SetServiceDoctorsRequest request, CatalogService s, CancellationToken ct) =>
                s.SetDoctorsAsync(serviceId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("SetServiceDoctors");

        catalog.MapGet("/services/{serviceId:guid}/prices", (Guid serviceId, CatalogService s, CancellationToken ct) => s.GetPricesAsync(serviceId, ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetServicePrices");

        catalog.MapPost("/services/{serviceId:guid}/prices", (Guid serviceId, SetPriceRequest request, CatalogService s, CancellationToken ct) =>
                s.SetPriceAsync(serviceId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("SetServicePrice");

        catalog.MapDelete("/services/{serviceId:guid}/prices/{priceId:guid}", async (Guid serviceId, Guid priceId, CatalogService s, CancellationToken ct) =>
            {
                await s.DeletePriceAsync(serviceId, priceId, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("DeleteServicePrice");
    }
}
