using System.Collections.Concurrent;
using System.Net;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Infrastructure.Maintenance;
using DentaClinicHub.Infrastructure.Outbox;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.IntegrationTests.Support;
using DentaClinicHub.Worker.Jobs;
using Hangfire;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Worker;

/// <summary>Worker host against a real SQL Server: outbox delivery, cleanup jobs, health and dashboard access.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class WorkerTests : IClassFixture<TwoClinicsDatabase>, IAsyncDisposable
{
    private const string FlakyType = "test.flaky";
    private const string TenantType = "test.tenant";
    private const string QuietType = "test.no-handlers";

    private readonly TwoClinicsDatabase _db;
    private readonly SqlServerFixture _sql;
    private readonly WorkerFactory _worker;
    private readonly ManualClock _clock = new(DateTimeOffset.UtcNow);
    private readonly HandlerLog _log = new();

    public WorkerTests(TwoClinicsDatabase db, SqlServerFixture sql)
    {
        _db = db;
        _sql = sql;
        _worker = new WorkerFactory(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = db.ConnectionString,
                ["Worker:ProcessingEnabled"] = "false",
                ["Outbox:BatchSize"] = "5",

                // Never contacted: the test sign-in replaces the OIDC challenge.
                ["Worker:Dashboard:Authority"] = "https://idp.invalid/realms/unused",
            },
            testAuth: true,
            services =>
            {
                services.AddSingleton<TimeProvider>(_clock);
                services.AddSingleton(_log);
                services.AddScoped<IOutboxHandler, AlwaysWorks>();
                services.AddScoped<IOutboxHandler, FailsOnce>();
                services.AddScoped<IOutboxHandler, TenantProbe>();
            });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private OutboxDispatcher Dispatcher => _worker.Services.GetRequiredService<OutboxDispatcher>();

    public async ValueTask DisposeAsync() => await _worker.DisposeAsync();

    [Fact]
    public async Task Health_endpoints_check_the_database_and_hangfire_storage()
    {
        using var http = _worker.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(new Uri("/health/live", UriKind.Relative), Ct)).StatusCode);
        var ready = await http.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task Hangfire_dashboard_is_only_for_superadmin()
    {
        var url = new Uri("/jobs", UriKind.Relative);

        using var anonymous = _worker.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url, Ct)).StatusCode);

        // A clinic owner is signed in but has no platform role.
        using var owner = _worker.CreateClient();
        owner.DefaultRequestHeaders.Add(TestAuthHandler.Header, TwoClinicsDatabase.OwnerA);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(new Uri("/jobs/stats", UriKind.Relative), Ct)).StatusCode);

        using var superadmin = _worker.CreateClient();
        superadmin.DefaultRequestHeaders.Add(TestAuthHandler.Header, "platform-admin");
        superadmin.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "superadmin");
        var page = await superadmin.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("DentaClinicHub Worker", await page.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Message_is_delivered_with_its_tenant_context()
    {
        var id = await AddMessageAsync(_db.TenantA, TenantType);

        await DispatchAllAsync();

        var seen = Assert.Single(_log.TenantProbe, p => p.MessageId == id);
        Assert.Equal(_db.TenantA, seen.TenantId);
        Assert.Equal(1, seen.BranchCount); // tenant A's data, and only tenant A's

        var message = await LoadAsync(id);
        Assert.NotNull(message.ProcessedAtUtc);
        Assert.Null(message.LockedUntilUtc);
        Assert.Equal(0, message.Attempts);
    }

    [Fact]
    public async Task Failed_handler_is_retried_after_backoff_and_succeeded_handlers_are_not_run_again()
    {
        var id = await AddMessageAsync(_db.TenantA, FlakyType);

        await DispatchAllAsync();
        var failed = await LoadAsync(id);
        Assert.Null(failed.ProcessedAtUtc);
        Assert.Equal(1, failed.Attempts);
        Assert.Equal(_clock.Now.AddSeconds(30), failed.NextAttemptAtUtc);
        Assert.StartsWith("fails-once: InvalidOperationException", failed.LastError, StringComparison.Ordinal);
        Assert.Equal(1, _log.Count("always-works", id));

        // Not due yet: nothing happens.
        await DispatchAllAsync();
        Assert.Equal(1, _log.Count("fails-once", id));

        _clock.Now = _clock.Now.AddSeconds(31);
        await DispatchAllAsync();

        var done = await LoadAsync(id);
        Assert.NotNull(done.ProcessedAtUtc);
        Assert.Equal(1, _log.Count("always-works", id));
        Assert.Equal(2, _log.Count("fails-once", id));

        await using var scope = _worker.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var handlers = await db.OutboxDeliveries.Where(d => d.MessageId == id).Select(d => d.Handler).OrderBy(h => h).ToListAsync(Ct);
        Assert.Equal(["always-works", "fails-once"], handlers);
    }

    [Fact]
    public async Task Message_without_handlers_is_marked_processed()
    {
        var id = await AddMessageAsync(null, QuietType);
        await DispatchAllAsync();
        Assert.NotNull((await LoadAsync(id)).ProcessedAtUtc);
    }

    [Fact]
    public async Task Concurrent_workers_never_claim_the_same_message()
    {
        await DispatchAllAsync();
        var mine = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            mine.Add(await AddMessageAsync(null, QuietType));
        }

        var claims = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Dispatcher.ClaimBatchAsync(Ct), Ct)));
        var all = claims.SelectMany(c => c).ToList();

        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.All(mine, id => Assert.Contains(id, all));

        // Leased messages are not handed out again until the lease ends.
        Assert.Empty(await Dispatcher.ClaimBatchAsync(Ct));
        _clock.Now = _clock.Now.AddMinutes(6);
        Assert.NotEmpty(await Dispatcher.ClaimBatchAsync(Ct));
        await DispatchAllAsync();
    }

    [Fact]
    public async Task Cleanup_deletes_only_expired_idempotency_records_and_old_processed_messages()
    {
        var now = _clock.Now;
        Guid expired;
        Guid fresh;
        Guid oldProcessed;
        Guid recentProcessed;
        Guid oldPending;
        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(_db.TenantA))
            {
                var e = new IdempotencyRecord(_db.TenantA, "expired-" + Guid.NewGuid(), new string('c', 64), now.AddHours(-25), TimeSpan.FromHours(24));
                var f = new IdempotencyRecord(_db.TenantA, "fresh-" + Guid.NewGuid(), new string('d', 64), now.AddHours(-1), TimeSpan.FromHours(24));
                db.IdempotencyRecords.AddRange(e, f);
                await db.SaveChangesAsync(Ct);
                (expired, fresh) = (e.Id, f.Id);
            }

            var op = new OutboxMessage(null, QuietType, "{}", now.AddDays(-40));
            op.MarkProcessed(now.AddDays(-31));
            var rp = new OutboxMessage(null, QuietType, "{}", now.AddDays(-2));
            rp.MarkProcessed(now.AddDays(-1));
            var pending = new OutboxMessage(null, "test.parked", "{}", now.AddDays(-40));
            for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
            {
                pending.MarkFailed("dead letter", now.AddDays(-40));
            }

            db.OutboxMessages.AddRange(op, rp, pending);
            await db.SaveChangesAsync(Ct);
            db.OutboxDeliveries.Add(new OutboxDelivery(op.Id, "always-works", now.AddDays(-31)));
            await db.SaveChangesAsync(Ct);
            (oldProcessed, recentProcessed, oldPending) = (op.Id, rp.Id, pending.Id);
        }

        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var jobs = ActivatorUtilities.CreateInstance<MaintenanceJobs>(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<PlatformCleanup>());
            Assert.True(await jobs.DeleteExpiredIdempotencyRecordsAsync(Ct) >= 1);
            Assert.True(await jobs.DeleteProcessedOutboxMessagesAsync(Ct) >= 1);
        }

        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(_db.TenantA))
            {
                var left = await db.IdempotencyRecords.Select(r => r.Id).ToListAsync(Ct);
                Assert.DoesNotContain(expired, left);
                Assert.Contains(fresh, left);
                Assert.Contains(await db.IdempotencyRecords.Where(r => r.Key == "key-1").Select(r => r.Id).SingleAsync(Ct), left);
            }

            var messages = await db.OutboxMessages.Select(m => m.Id).ToListAsync(Ct);
            Assert.DoesNotContain(oldProcessed, messages);
            Assert.Contains(recentProcessed, messages);
            Assert.Contains(oldPending, messages); // a dead letter stays for a person to look at
            Assert.False(await db.OutboxDeliveries.AnyAsync(d => d.MessageId == oldProcessed, Ct));
        }
    }

    [Fact]
    public async Task Cleanup_deletes_import_drafts_older_than_a_week_with_their_cells()
    {
        var now = _clock.Now;
        Guid oldDraft;
        Guid freshDraft;
        Guid oldCommitted;
        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(_db.TenantA))
            {
                ImportBatch Batch(DateTimeOffset createdAt)
                {
                    var batch = new ImportBatch(_db.TenantA, ImportKind.Patients, "list.csv", new string('a', 64), "[]", "{}", 1, null, createdAt);
                    db.ImportBatches.Add(batch);
                    db.ImportRows.Add(new ImportRow(_db.TenantA, batch.Id, 2, "[\"Doe\",\"Jane\"]"));
                    return batch;
                }

                var old = Batch(now.AddDays(-8));
                var fresh = Batch(now.AddDays(-1));
                var committed = Batch(now.AddDays(-30));
                committed.Commit(0, 1, now.AddDays(-30));
                await db.SaveChangesAsync(Ct);
                (oldDraft, freshDraft, oldCommitted) = (old.Id, fresh.Id, committed.Id);
            }
        }

        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var jobs = ActivatorUtilities.CreateInstance<MaintenanceJobs>(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<PlatformCleanup>());
            Assert.True(await jobs.DeleteStaleImportDraftsAsync(Ct) >= 1);
        }

        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(_db.TenantA))
            {
                var batches = await db.ImportBatches.Select(b => b.Id).ToListAsync(Ct);
                Assert.DoesNotContain(oldDraft, batches);
                Assert.Contains(freshDraft, batches);
                Assert.Contains(oldCommitted, batches);
                Assert.False(await db.ImportRows.AnyAsync(r => r.BatchId == oldDraft, Ct));
            }
        }
    }

    [Fact]
    public void Recurring_cleanup_jobs_are_registered_in_hangfire()
    {
        MaintenanceJobs.Register(_worker.Services.GetRequiredService<IRecurringJobManager>());
        RecallJobs.Register(_worker.Services.GetRequiredService<IRecurringJobManager>());

        using var connection = _worker.Services.GetRequiredService<JobStorage>().GetConnection();
        var jobs = connection.GetRecurringJobs().ToDictionary(j => j.Id, j => j.Cron);
        Assert.Equal(Cron.Hourly(), jobs[MaintenanceJobs.IdempotencyCleanupId]);
        Assert.Equal(Cron.Daily(3), jobs[MaintenanceJobs.OutboxCleanupId]);
        Assert.Equal(Cron.Daily(4), jobs[MaintenanceJobs.ImportDraftsCleanupId]);
        Assert.Equal(Cron.Daily(2), jobs[RecallJobs.RecalculateId]);
    }

    [Fact]
    public async Task Nightly_recall_run_goes_through_every_clinic_in_its_own_tenant()
    {
        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(_db.TenantB))
            {
                // The fixture items have no recall rule behind them, so the run removes them in both clinics.
                Assert.True(await db.PatientRecalls.AnyAsync(Ct));
            }
        }

        var job = ActivatorUtilities.CreateInstance<RecallJobs>(_worker.Services);
        Assert.Equal(0, await job.RecalculateAllAsync(Ct));

        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var tenant in new[] { _db.TenantA, _db.TenantB })
            {
                using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(tenant))
                {
                    Assert.False(await db.PatientRecalls.AnyAsync(Ct));
                }
            }
        }
    }

    [Fact]
    public async Task Worker_start_waits_for_a_migrated_database_and_gives_up_after_the_timeout()
    {
        // The Worker never migrates; it waits for the API's migration step.
        await using (var scope = _worker.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>()
                .WaitUntilUpToDateAsync(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200), Ct);
        }

        var missing = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_sql.DatabaseConnectionString("dch_missing_" + Guid.NewGuid().ToString("N")[..8]))
            .Options;
        await using var db = new AppDbContext(missing, new TenantContext(), TimeProvider.System);
        var migrator = new DatabaseMigrator(db, Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseMigrator>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            migrator.WaitUntilUpToDateAsync(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(200), Ct));
    }

    private async Task<Guid> AddMessageAsync(Guid? tenantId, string type)
    {
        await using var scope = _worker.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = new OutboxMessage(tenantId, type, "{}", _clock.Now);
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync(Ct);
        return message.Id;
    }

    private async Task<OutboxMessage> LoadAsync(Guid id)
    {
        await using var scope = _worker.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, Ct);
    }

    private async Task DispatchAllAsync()
    {
        for (var i = 0; i < 50 && await Dispatcher.DispatchBatchAsync(Ct) > 0; i++)
        {
        }
    }

    internal sealed class HandlerLog
    {
        private readonly ConcurrentQueue<(string Handler, Guid MessageId)> _calls = new();

        public ConcurrentQueue<(Guid MessageId, Guid? TenantId, int BranchCount)> TenantProbe { get; } = new();

        public void Add(string handler, Guid messageId) => _calls.Enqueue((handler, messageId));

        public int Count(string handler, Guid messageId) => _calls.Count(c => c.Handler == handler && c.MessageId == messageId);
    }

    private sealed class AlwaysWorks(HandlerLog log) : IOutboxHandler
    {
        public string MessageType => FlakyType;

        public string Name => "always-works";

        public Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken)
        {
            log.Add(Name, message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class FailsOnce(HandlerLog log) : IOutboxHandler
    {
        public string MessageType => FlakyType;

        public string Name => "fails-once";

        public Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken)
        {
            log.Add(Name, message.Id);
            return message.Attempt == 1
                ? throw new InvalidOperationException("Simulated outage")
                : Task.CompletedTask;
        }
    }

    private sealed class TenantProbe(HandlerLog log, ITenantContext tenant, AppDbContext db) : IOutboxHandler
    {
        public string MessageType => TenantType;

        public string Name => "tenant-probe";

        public async Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken)
        {
            var branches = await db.Branches.CountAsync(cancellationToken);
            log.TenantProbe.Enqueue((message.Id, tenant.TenantId, branches));
        }
    }
}
