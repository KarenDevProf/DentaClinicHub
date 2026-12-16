using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Catalog;

/// <summary>Task 2.5: categories, services, prices per branch with history, doctors of a service.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class CatalogApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private static Uri Url(Guid tenantId, string path) => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
    }

    private async Task<(HttpClient Owner, Guid Category)> OwnerAsync()
    {
        var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var categories = (await owner.GetFromJsonAsync<List<CategoryResponse>>(Url(_data.TenantA, "/service-categories"), Ct))!;
        return (owner, categories.Single(c => c.Code == "Surgery").Id);
    }

    [Fact]
    public async Task Clinic_starts_with_standard_categories_and_adds_its_own()
    {
        var (owner, _) = await OwnerAsync();
        using var _owner = owner;

        var categories = (await owner.GetFromJsonAsync<List<CategoryResponse>>(Url(_data.TenantA, "/service-categories"), Ct))!;
        Assert.Equal(10, categories.Count);
        Assert.Equal("Consultation", categories[0].Code);

        var own = await ReadAsync<CategoryResponse>(owner.PostAsJsonAsync(Url(_data.TenantA, "/service-categories"), new SaveCategoryRequest("Whitening"), Ct));
        var again = await owner.PostAsJsonAsync(Url(_data.TenantA, "/service-categories"), new SaveCategoryRequest("Whitening"), Ct);
        Assert.Null(own.Code);
        Assert.Equal("duplicate", await CodeAsync(again));

        // Therapy holds the seeded "Filling" service.
        var therapy = categories.Single(c => c.Code == "Therapy").Id;
        Assert.Equal("hasActiveServices", await CodeAsync(await owner.PostAsync(Url(_data.TenantA, $"/service-categories/{therapy}/archive"), null, Ct)));
        var archived = await ReadAsync<CategoryResponse>(owner.PostAsync(Url(_data.TenantA, $"/service-categories/{own.Id}/archive"), null, Ct));
        Assert.True(archived.IsArchived);
        var intoArchived = await owner.PostAsJsonAsync(Url(_data.TenantA, "/services"), new SaveServiceRequest(own.Id, "Home bleaching", null, 30, null, null, null), Ct);
        Assert.Equal("archived", await CodeAsync(intoArchived));
    }

    [Fact]
    public async Task Prices_per_branch_with_history_and_future_changes()
    {
        var (owner, surgery) = await OwnerAsync();
        using var _owner = owner;
        var branch = Assert.Single((await owner.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!).Id;

        var service = await ReadAsync<ServiceResponse>(owner.PostAsJsonAsync(Url(_data.TenantA, "/services"),
            new SaveServiceRequest(surgery, "Tooth extraction", "Simple", 30, "86.10", null, 15000m), Ct));
        Assert.Equal(15000m, service.Price);
        Assert.Equal(new BranchPriceDto(branch, 15000m, false), Assert.Single(service.BranchPrices));

        var prices = Url(_data.TenantA, $"/services/{service.Id}/prices");
        await ReadAsync<PriceResponse>(owner.PostAsJsonAsync(prices, new SetPriceRequest(branch, 17000m, null), Ct));
        var nextMonth = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
        var future = await ReadAsync<PriceResponse>(owner.PostAsJsonAsync(prices, new SetPriceRequest(null, 16000m, nextMonth), Ct));
        Assert.True(future.IsFuture);
        Assert.Equal(nextMonth, future.EffectiveFrom);
        Assert.Equal("AMD", future.Currency);

        var list = (await owner.GetFromJsonAsync<List<ServiceResponse>>(Url(_data.TenantA, "/services"), Ct))!;
        var current = list.Single(s => s.Id == service.Id);
        Assert.Equal(15000m, current.Price);
        Assert.Equal(new BranchPriceDto(branch, 17000m, true), Assert.Single(current.BranchPrices));

        var history = (await owner.GetFromJsonAsync<List<PriceResponse>>(prices, Ct))!;
        Assert.Equal([16000m, 17000m, 15000m], history.Select(p => p.Amount));

        var past = await owner.PostAsJsonAsync(prices, new SetPriceRequest(null, 1m, nextMonth.AddDays(-60)), Ct);
        var sameDay = await owner.PostAsJsonAsync(prices, new SetPriceRequest(null, 2m, nextMonth), Ct);
        var fraction = await owner.PostAsJsonAsync(prices, new SetPriceRequest(null, 10.5m, null), Ct);
        Assert.Equal("invalid", await CodeAsync(past));
        Assert.Equal("duplicate", await CodeAsync(sameDay));
        Assert.Equal("invalid", await CodeAsync(fraction));

        var inEffect = history.Single(p => p.Amount == 15000m);
        Assert.Equal("alreadyEffective", await CodeAsync(await owner.DeleteAsync(new Uri($"{prices}/{inEffect.Id}", UriKind.Relative), Ct)));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(new Uri($"{prices}/{future.Id}", UriKind.Relative), Ct)).StatusCode);
    }

    [Fact]
    public async Task Only_doctors_of_the_clinic_provide_a_service()
    {
        var (owner, surgery) = await OwnerAsync();
        using var _owner = owner;
        var members = (await owner.GetFromJsonAsync<List<MemberResponse>>(Url(_data.TenantA, "/members"), Ct))!;
        var doctor = members.Single(m => m.Email == "doctor@ab.test").MembershipId;
        var receptionist = members.Single(m => m.Email == "reception@a.test").MembershipId;
        var service = await ReadAsync<ServiceResponse>(owner.PostAsJsonAsync(Url(_data.TenantA, "/services"),
            new SaveServiceRequest(surgery, "Implant", null, 90, null, null, null), Ct));
        var url = Url(_data.TenantA, $"/services/{service.Id}/doctors");

        var saved = await ReadAsync<ServiceResponse>(owner.PutAsJsonAsync(url, new SetServiceDoctorsRequest([new(doctor, 120)]), Ct));
        Assert.Equal([new ServiceDoctorDto(doctor, 120)], saved.Doctors);

        Assert.Equal("notDoctor", await CodeAsync(await owner.PutAsJsonAsync(url, new SetServiceDoctorsRequest([new(receptionist, null)]), Ct)));
        Assert.Equal("invalid", await CodeAsync(await owner.PutAsJsonAsync(url, new SetServiceDoctorsRequest([new(doctor, 7)]), Ct)));

        // The same doctor's membership in clinic B is unknown here.
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var doctorInB = (await ownerB.GetFromJsonAsync<List<MemberResponse>>(Url(_data.TenantB, "/members"), Ct))!.Single(m => m.Email == "doctor@ab.test").MembershipId;
        Assert.Equal("notDoctor", await CodeAsync(await owner.PutAsJsonAsync(url, new SetServiceDoctorsRequest([new(doctorInB, null)]), Ct)));
    }

    [Fact]
    public async Task Reception_reads_prices_but_cannot_change_them_and_other_clinics_stay_hidden()
    {
        using var receptionist = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);

        var services = (await receptionist.GetFromJsonAsync<List<ServiceResponse>>(Url(_data.TenantA, "/services"), Ct))!;
        var filling = Assert.Single(services);
        Assert.Equal(20000m, filling.Price);
        var change = await receptionist.PostAsJsonAsync(Url(_data.TenantA, $"/services/{filling.Id}/prices"), new SetPriceRequest(null, 1m, null), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);

        var serviceOfB = Assert.Single((await ownerB.GetFromJsonAsync<List<ServiceResponse>>(Url(_data.TenantB, "/services"), Ct))!).Id;
        var branchOfB = Assert.Single((await ownerB.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct))!).Id;
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url(_data.TenantA, $"/services/{serviceOfB}/prices"), Ct)).StatusCode);
        var foreignBranch = await ownerA.PostAsJsonAsync(Url(_data.TenantA, $"/services/{filling.Id}/prices"), new SetPriceRequest(branchOfB, 1m, null), Ct);
        Assert.Equal("invalid", await CodeAsync(foreignBranch));
    }
}
