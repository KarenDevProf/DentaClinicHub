using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Catalog;

/// <summary>Service categories, services, prices with history and the doctors who provide a service (task 2.5).</summary>
public sealed class CatalogService(IAppDbContext db, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<IReadOnlyList<CategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken)
    {
        var categories = await db.ServiceCategories.AsNoTracking()
            .OrderBy(c => c.IsArchived).ThenBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. categories.Select(ToResponse)];
    }

    public async Task<CategoryResponse> CreateCategoryAsync(SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var next = await db.ServiceCategories.MaxAsync(c => (int?)c.SortOrder, cancellationToken).ConfigureAwait(false) ?? -1;
        var category = ServiceCategory.CreateCustom(RequireTenant(), request.Name, next + 1);
        await EnsureUniqueCategoryAsync(category, cancellationToken).ConfigureAwait(false);
        db.ServiceCategories.Add(category);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(category);
    }

    public async Task<CategoryResponse> RenameCategoryAsync(Guid categoryId, SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var category = await LoadCategoryAsync(categoryId, cancellationToken).ConfigureAwait(false);
        category.Rename(request.Name);
        await EnsureUniqueCategoryAsync(category, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(category);
    }

    public async Task<CategoryResponse> SetCategoryArchivedAsync(Guid categoryId, bool archived, CancellationToken cancellationToken)
    {
        var category = await LoadCategoryAsync(categoryId, cancellationToken).ConfigureAwait(false);
        if (archived && await db.Services.AnyAsync(s => s.CategoryId == categoryId && !s.IsArchived, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("category", ValidationCodes.HasActiveServices, "Archive or move the services of the category first.");
        }

        if (archived)
        {
            category.Archive();
        }
        else
        {
            category.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(category);
    }

    public async Task<IReadOnlyList<ServiceResponse>> GetServicesAsync(CancellationToken cancellationToken)
    {
        var services = await db.Services.AsNoTracking().Include(s => s.Doctors)
            .OrderBy(s => s.IsArchived).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var prices = (await db.ServicePrices.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(p => p.ServiceId);
        var branchIds = await ActiveBranchIdsAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return [.. services.Select(s => ToResponse(s, prices[s.Id], branchIds, now))];
    }

    public async Task<ServiceResponse> CreateServiceAsync(SaveServiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureActiveCategoryAsync(request.CategoryId, cancellationToken).ConfigureAwait(false);
        var service = new DentalService(RequireTenant(), ToDetails(request));
        service.SetRecall(request.RecallIntervalMonths);
        service.SetChartCondition(request.ChartCondition);
        await EnsureUniqueServiceAsync(service, cancellationToken).ConfigureAwait(false);
        db.Services.Add(service);
        if (request.Price is { } amount)
        {
            var now = clock.GetUtcNow();
            db.ServicePrices.Add(new ServicePrice(service.TenantId, service.Id, null, amount, now, now));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetServiceAsync(service.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ServiceResponse> UpdateServiceAsync(Guid serviceId, SaveServiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var service = await LoadServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
        if (request.CategoryId != service.CategoryId)
        {
            await EnsureActiveCategoryAsync(request.CategoryId, cancellationToken).ConfigureAwait(false);
        }

        service.Update(ToDetails(request));
        service.SetRecall(request.RecallIntervalMonths);
        service.SetChartCondition(request.ChartCondition);
        await EnsureUniqueServiceAsync(service, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ServiceResponse> SetServiceArchivedAsync(Guid serviceId, bool archived, CancellationToken cancellationToken)
    {
        var service = await LoadServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
        if (archived)
        {
            service.Archive();
        }
        else
        {
            await EnsureActiveCategoryAsync(service.CategoryId, cancellationToken).ConfigureAwait(false);
            service.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ServiceResponse> SetDoctorsAsync(Guid serviceId, SetServiceDoctorsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var service = await LoadServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
        var doctors = request.Doctors ?? [];
        var ids = doctors.Select(d => d.MembershipId).Distinct().ToList();

        // Only members of this clinic with the Doctor role (a foreign membership is not visible here at all).
        var doctorRoleId = await db.Roles.Where(r => r.Code == RoleTemplates.Doctor).Select(r => r.Id).SingleAsync(cancellationToken).ConfigureAwait(false);
        var valid = await db.Memberships
            .CountAsync(m => ids.Contains(m.Id) && m.Status != MembershipStatus.Disabled && m.Roles.Any(r => r.RoleId == doctorRoleId), cancellationToken)
            .ConfigureAwait(false);
        if (valid != ids.Count)
        {
            throw new DomainValidationException("doctors", ValidationCodes.NotDoctor, "Only active doctors of the clinic can provide a service.");
        }

        service.SetDoctors([.. doctors.Select(d => (d.MembershipId, d.DurationMinutes))]);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>All prices of the service, newest first: the price history.</summary>
    public async Task<IReadOnlyList<PriceResponse>> GetPricesAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        await LoadServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
        var zone = await ClinicTimeZoneAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var prices = await db.ServicePrices.AsNoTracking().Where(p => p.ServiceId == serviceId)
            .OrderByDescending(p => p.EffectiveFromUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. prices.Select(p => ToResponse(p, zone, now))];
    }

    public async Task<PriceResponse> SetPriceAsync(Guid serviceId, SetPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var service = await LoadServiceAsync(serviceId, cancellationToken).ConfigureAwait(false);
        if (request.BranchId is { } branchId && !await db.Branches.AnyAsync(b => b.Id == branchId && !b.IsArchived, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("branchId", ValidationCodes.Invalid, "Unknown or archived branch.");
        }

        var zone = await ClinicTimeZoneAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var from = request.EffectiveFrom ?? today;
        if (from < today)
        {
            throw new DomainValidationException("effectiveFrom", ValidationCodes.Invalid, "A price cannot start in the past: history is not rewritten.");
        }

        var effectiveFromUtc = from == today
            ? now
            : new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);
        if (from > today && await db.ServicePrices.AnyAsync(
                p => p.ServiceId == serviceId && p.BranchId == request.BranchId && p.EffectiveFromUtc == effectiveFromUtc, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("effectiveFrom", ValidationCodes.Duplicate, "There is already a price from this day.");
        }

        var price = new ServicePrice(service.TenantId, serviceId, request.BranchId, request.Amount, effectiveFromUtc, now);
        db.ServicePrices.Add(price);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(price, zone, now);
    }

    /// <summary>Only a price that has not started yet can be deleted.</summary>
    public async Task DeletePriceAsync(Guid serviceId, Guid priceId, CancellationToken cancellationToken)
    {
        var price = await db.ServicePrices.SingleOrDefaultAsync(p => p.Id == priceId && p.ServiceId == serviceId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (price.EffectiveFromUtc <= clock.GetUtcNow())
        {
            throw new DomainValidationException("priceId", ValidationCodes.AlreadyEffective, "A price in effect is history and stays.");
        }

        db.ServicePrices.Remove(price);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<ServiceResponse> GetServiceAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        var service = await db.Services.AsNoTracking().Include(s => s.Doctors).SingleAsync(s => s.Id == serviceId, cancellationToken).ConfigureAwait(false);
        var prices = await db.ServicePrices.AsNoTracking().Where(p => p.ServiceId == serviceId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var branchIds = await ActiveBranchIdsAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(service, prices, branchIds, clock.GetUtcNow());
    }

    private async Task<List<Guid>> ActiveBranchIdsAsync(CancellationToken cancellationToken) =>
        await db.Branches.AsNoTracking().Where(b => !b.IsArchived).OrderBy(b => b.Name).Select(b => b.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    private async Task<ServiceCategory> LoadCategoryAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await db.ServiceCategories.SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<DentalService> LoadServiceAsync(Guid serviceId, CancellationToken cancellationToken) =>
        await db.Services.Include(s => s.Doctors).SingleOrDefaultAsync(s => s.Id == serviceId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task EnsureActiveCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await db.ServiceCategories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainValidationException("categoryId", ValidationCodes.Invalid, "Unknown category.");
        if (category.IsArchived)
        {
            throw new DomainValidationException("categoryId", ValidationCodes.Archived, "The category is archived.");
        }
    }

    private async Task EnsureUniqueCategoryAsync(ServiceCategory category, CancellationToken cancellationToken)
    {
        if (await db.ServiceCategories.AnyAsync(c => c.Id != category.Id && c.Name == category.Name, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("name", ValidationCodes.Duplicate, "A category with this name already exists.");
        }
    }

    private async Task EnsureUniqueServiceAsync(DentalService service, CancellationToken cancellationToken)
    {
        if (await db.Services.AnyAsync(s => s.Id != service.Id && s.Name == service.Name, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("name", ValidationCodes.Duplicate, "A service with this name already exists.");
        }
    }

    private async Task<TimeZoneInfo> ClinicTimeZoneAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var id = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.TimeZoneId).SingleAsync(cancellationToken).ConfigureAwait(false);
        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    private Guid RequireTenant() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private static ServiceDetails ToDetails(SaveServiceRequest r) =>
        new(r.CategoryId, r.Name, r.Description, r.DurationMinutes, r.ClassificationCode, r.HealthServiceCode);

    private static CategoryResponse ToResponse(ServiceCategory c) => new(c.Id, c.Code, c.Name, c.IsArchived);

    private static ServiceResponse ToResponse(DentalService s, IEnumerable<ServicePrice> prices, IReadOnlyList<Guid> branchIds, DateTimeOffset now)
    {
        var list = prices.ToList();
        var clinicPrice = ServicePrice.EffectiveAt(list, null, now);
        return new ServiceResponse(
            s.Id, s.CategoryId, s.Name, s.Description, s.DurationMinutes, s.ClassificationCode, s.HealthServiceCode, s.IsArchived,
            clinicPrice?.Amount,
            [.. branchIds.Select(b =>
            {
                var p = ServicePrice.EffectiveAt(list, b, now);
                return new BranchPriceDto(b, p?.Amount, p?.BranchId == b);
            })],
            [.. s.Doctors.Select(d => new ServiceDoctorDto(d.MembershipId, d.DurationMinutes))],
            s.RecallIntervalMonths,
            s.ChartCondition);
    }

    private static PriceResponse ToResponse(ServicePrice p, TimeZoneInfo zone, DateTimeOffset now) => new(
        p.Id, p.BranchId, p.Amount, ServicePrice.Currency, p.EffectiveFromUtc,
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(p.EffectiveFromUtc, zone).DateTime),
        p.EffectiveFromUtc > now);
}
