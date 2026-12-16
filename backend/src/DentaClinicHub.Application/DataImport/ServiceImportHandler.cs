using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.DataImport;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// Price list rows: a service with its category, duration and price (AMD, whole drams). The category is a standard one
/// (by code or its hy/ru/en name), an own category of the clinic, or a new own category created on commit. A service
/// whose name already exists in the catalog or earlier in the file is a duplicate (names are unique in a catalog).
/// </summary>
internal sealed class ServiceImportHandler(IAppDbContext db, Guid tenantId, DateTimeOffset now) : IImportRowHandler
{
    /// <summary>Standard category names as the Business app shows them (keep in line with its translations).</summary>
    private static readonly Dictionary<string, string[]> StandardNames = new()
    {
        ["Consultation"] = ["Խորհրդատվություն", "Консультации", "Консультация", "Consultations"],
        ["Diagnostics"] = ["Ախտորոշում", "Диагностика", "Diagnostics"],
        ["Therapy"] = ["Թերապիա", "Терапия", "Restorative dentistry"],
        ["Endodontics"] = ["Էնդոդոնտիա", "Эндодонтия", "Endodontics"],
        ["Surgery"] = ["Վիրաբուժություն", "Хирургия", "Oral surgery"],
        ["Implantology"] = ["Իմպլանտացիա", "Имплантация", "Implants"],
        ["Orthodontics"] = ["Օրթոդոնտիա", "Ортодонтия", "Orthodontics"],
        ["Prosthodontics"] = ["Օրթոպեդիա", "Ортопедия", "Prosthodontics"],
        ["Pediatric"] = ["Մանկական ստոմատոլոգիա", "Детская стоматология", "Pediatric dentistry"],
        ["HygieneAesthetics"] = ["Հիգիենա և էսթետիկա", "Гигиена и эстетика", "Hygiene and aesthetics"],
    };

    private readonly Dictionary<string, ServiceCategory> _newCategories = [];
    private Dictionary<string, ServiceCategory> _categories = [];
    private int _nextSortOrder;

    public async Task<IReadOnlyList<ImportRowResult>> EvaluateAsync(
        IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, int> mapping, CancellationToken cancellationToken)
    {
        var categories = await db.ServiceCategories.ToListAsync(cancellationToken).ConfigureAwait(false);
        _nextSortOrder = categories.Count == 0 ? 0 : categories.Max(c => c.SortOrder) + 1;
        _categories = [];
        foreach (var category in categories.OrderBy(c => c.IsArchived))
        {
            var names = category.Code is { } code
                ? [code, .. StandardNames.GetValueOrDefault(code, [])]
                : new[] { category.Name! };
            foreach (var name in names)
            {
                _categories.TryAdd(ImportFields.Normalize(name), category);
            }
        }

        var existing = (await db.Services.AsNoTracking().Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var results = rows.Select(r => Parse(r, mapping)).ToList();
        var fingerprints = results.Where(r => r.Fingerprint != null).Select(r => r.Fingerprint).Distinct().ToList();
        var imported = await PatientImportHandler.ImportedAsync(db, fingerprints, cancellationToken).ConfigureAwait(false);
        var earlier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in results)
        {
            if (result.Plan is not ServicePlan plan)
            {
                continue;
            }

            if (imported.Contains(result.Fingerprint!))
            {
                result.MarkDuplicate(ImportRowResult.AlreadyImported, null, null, null);
            }
            else if (existing.TryGetValue(plan.Details.Name, out var serviceId))
            {
                result.MarkDuplicate(ImportRowResult.Duplicate, serviceId, plan.Details.Name, null);
            }
            else if (earlier.TryGetValue(plan.Details.Name, out var rowNumber))
            {
                result.MarkDuplicate(ImportRowResult.Duplicate, null, null, rowNumber);
            }
            else
            {
                earlier[plan.Details.Name] = result.Row.RowNumber;
            }
        }

        return results;
    }

    public Task<Guid> CreateAsync(ImportRowResult row, CancellationToken cancellationToken)
    {
        var plan = (ServicePlan)row.Plan!;
        var categoryId = plan.CategoryId;
        if (categoryId is null)
        {
            var key = ImportFields.Normalize(plan.NewCategoryName);
            if (!_newCategories.TryGetValue(key, out var category))
            {
                category = ServiceCategory.CreateCustom(tenantId, plan.NewCategoryName!, _nextSortOrder++);
                db.ServiceCategories.Add(category);
                _newCategories[key] = category;
            }

            categoryId = category.Id;
        }

        var service = new DentalService(tenantId, plan.Details with { CategoryId = categoryId.Value });
        service.SetRecall(plan.RecallIntervalMonths);
        db.Services.Add(service);
        if (plan.Price is { } amount)
        {
            db.ServicePrices.Add(new ServicePrice(tenantId, service.Id, null, amount, now, now));
        }

        return Task.FromResult(service.Id);
    }

    private ImportRowResult Parse(ImportRow row, IReadOnlyDictionary<string, int> mapping)
    {
        var values = ImportCells.Values(row, ImportFields.Services, mapping);
        var result = new ImportRowResult(row, values);
        string? V(string key) => ImportCells.Value(values, key);

        Guid? categoryId = null;
        string? newCategory = null;
        var categoryText = V("category");
        if (categoryText is null)
        {
            result.AddIssue("category", ValidationCodes.Required);
        }
        else if (_categories.TryGetValue(ImportFields.Normalize(categoryText), out var category))
        {
            if (category.IsArchived)
            {
                result.AddIssue("category", ValidationCodes.Archived);
            }

            categoryId = category.Id;
        }
        else
        {
            newCategory = Validate(result, () => ServiceCategory.CreateCustom(tenantId, categoryText, 0), "category")?.Name;
        }

        if (!ImportValues.TryWholeNumber(V("durationMinutes"), out var duration))
        {
            result.AddIssue("durationMinutes", ValidationCodes.Invalid);
        }
        else if (duration is null)
        {
            result.AddIssue("durationMinutes", ValidationCodes.Required);
        }

        if (!ImportValues.TryAmount(V("price"), out var price))
        {
            result.AddIssue("price", ValidationCodes.Invalid);
        }
        else if (price is { } amount)
        {
            Validate(result, () => new ServicePrice(tenantId, Guid.NewGuid(), null, amount, now, now), "price");
        }

        if (!ImportValues.TryWholeNumber(V("recallIntervalMonths"), out var recall))
        {
            result.AddIssue("recallIntervalMonths", ValidationCodes.Invalid);
        }

        var details = new ServiceDetails(
            categoryId ?? Guid.Empty, V("name") ?? string.Empty, null, duration ?? DentalService.MinDuration,
            V("classificationCode"), V("healthServiceCode"));
        var service = Validate(result, () =>
        {
            var s = new DentalService(tenantId, details);
            s.SetRecall(recall);
            return s;
        });

        if (result.Issues.Count > 0 || service is null)
        {
            result.Status = ImportRowResult.Error;
            return result;
        }

        result.Plan = new ServicePlan(details with { Name = service.Name }, categoryId, newCategory, price, recall);
        result.Fingerprint = ImportCells.Fingerprint($"services|{service.Name.ToUpperInvariant()}");
        return result;
    }

    /// <summary>Runs a domain check and records its problem against the row (the field the domain names, or <paramref name="field"/>).</summary>
    private static T? Validate<T>(ImportRowResult result, Func<T> check, string? field = null)
        where T : class
    {
        try
        {
            return check();
        }
        catch (DomainValidationException ex)
        {
            result.AddIssue(field ?? ex.Field ?? "row", ex.Code);
            return null;
        }
    }

    private sealed record ServicePlan(ServiceDetails Details, Guid? CategoryId, string? NewCategoryName, decimal? Price, int? RecallIntervalMonths);
}
