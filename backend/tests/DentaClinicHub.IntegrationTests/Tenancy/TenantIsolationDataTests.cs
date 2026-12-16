using System.Reflection;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.IntegrationTests.Support;
using DentaClinicHub.SharedKernel;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Tenancy;

/// <summary>Isolation at the data layer: query filters, save guards and tenant-aware foreign keys.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class TenantIsolationDataTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Fact]
    public async Task Every_tenant_owned_table_returns_only_rows_of_the_current_tenant()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);

        foreach (var type in TenantOwnedTypes(db))
        {
            var tenantIds = await TenantIdsAsync(db, type, ignoreFilters: false);
            var all = await TenantIdsAsync(db, type, ignoreFilters: true);

            Assert.True(all.Contains(_data.TenantB), $"{type.Name}: test data must exist in clinic B");
            Assert.True(tenantIds.Count > 0, $"{type.Name}: clinic A should see its own rows");
            Assert.True(tenantIds.All(id => id == _data.TenantA), $"{type.Name}: rows of another clinic are visible");
        }
    }

    [Fact]
    public async Task Without_tenant_context_no_tenant_owned_rows_are_visible()
    {
        await using var scope = _data.CreateScope(null, out var db);

        foreach (var type in TenantOwnedTypes(db))
        {
            Assert.Empty(await TenantIdsAsync(db, type, ignoreFilters: false));
        }
    }

    [Fact]
    public void Every_tenant_owned_entity_has_a_query_filter()
    {
        using var scope = _data.CreateScope(null, out var db);

        var missing = db.Model.GetEntityTypes()
            .Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType) && e.GetDeclaredQueryFilters().Count == 0)
            .Select(e => e.ClrType.Name)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public async Task Saving_data_for_another_tenant_is_refused()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);

        db.Roles.Add(new Role(_data.TenantB, "Intruder", "Intruder", isSystem: false));

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Saving_tenant_owned_data_without_tenant_context_is_refused()
    {
        await using var scope = _data.CreateScope(null, out var db);

        db.Roles.Add(new Role(_data.TenantA, "NoContext", "NoContext", isSystem: false));

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Database_rejects_a_role_of_clinic_B_on_a_membership_of_clinic_A()
    {
        await using var scope = _data.CreateScope(null, out var db);
        var membershipA = await db.Memberships.IgnoreQueryFilters().Where(m => m.TenantId == _data.TenantA).Select(m => m.Id).FirstAsync(Ct);
        var roleB = await db.Roles.IgnoreQueryFilters().Where(r => r.TenantId == _data.TenantB).Select(r => r.Id).FirstAsync(Ct);

        // Bypass EF on purpose: the composite FK (TenantId, RoleId) must stop this even if application code is wrong.
        var ex = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO dbo.UserRoles (TenantId, MembershipId, RoleId) VALUES ({_data.TenantA}, {membershipA}, {roleB})", Ct));
        Assert.Contains("FOREIGN KEY", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Audit_log_is_append_only()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var entry = await db.AuditLog.FirstAsync(Ct);

        db.Entry(entry).Property(nameof(AuditLogEntry.Action)).CurrentValue = "Tampered";

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Tenant_creation_writes_an_outbox_message_without_personal_data()
    {
        await using var scope = _data.CreateScope(null, out var db);

        var message = await db.OutboxMessages.SingleAsync(m => m.TenantId == _data.TenantA, Ct);

        Assert.Equal("tenancy.tenant-created", message.Type);
        Assert.DoesNotContain("@", message.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_link_between_clinic_records_includes_the_clinic()
    {
        await using var scope = _data.CreateScope(null, out var db);

        // ADR 0004: a reference from one clinic record to another is a composite FK (TenantId, Id), so the database
        // itself refuses a record of clinic A that points to a patient, visit or file of clinic B.
        var links = db.Model.GetEntityTypes()
            .Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType))
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => typeof(ITenantOwned).IsAssignableFrom(fk.PrincipalEntityType.ClrType))
            .ToList();
        Assert.Contains(links, fk => fk.DeclaringEntityType.ClrType.Name == "PatientFile" && fk.PrincipalEntityType.ClrType.Name == "Encounter");

        var single = links
            .Where(fk => fk.Properties.All(p => p.Name != nameof(ITenantOwned.TenantId)))
            .Select(fk => $"{fk.DeclaringEntityType.ClrType.Name}.{string.Join(",", fk.Properties.Select(p => p.Name))} -> {fk.PrincipalEntityType.ClrType.Name}")
            .ToList();

        Assert.Empty(single);
    }

    [Fact]
    public async Task Migrations_match_the_model()
    {
        await using var scope = _data.CreateScope(null, out var db);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.False(db.Database.HasPendingModelChanges(), "Model changed without a migration: run dotnet ef migrations add");
    }

    private static List<Type> TenantOwnedTypes(AppDbContext db) =>
        db.Model.GetEntityTypes()
            .Select(e => e.ClrType)
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t))
            .ToList();

    private static Task<List<Guid>> TenantIdsAsync(AppDbContext db, Type type, bool ignoreFilters) =>
        (Task<List<Guid>>)typeof(TenantIsolationDataTests)
            .GetMethod(nameof(TenantIdsGenericAsync), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type)
            .Invoke(null, [db, ignoreFilters])!;

    private static async Task<List<Guid>> TenantIdsGenericAsync<T>(AppDbContext db, bool ignoreFilters)
        where T : class, ITenantOwned
    {
        IQueryable<T> query = db.Set<T>();
        if (ignoreFilters)
        {
            query = query.IgnoreQueryFilters();
        }

        return await query.Select(e => e.TenantId).Distinct().ToListAsync(Ct);
    }
}
